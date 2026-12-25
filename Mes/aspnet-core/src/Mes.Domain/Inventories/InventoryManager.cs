using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mes.Documents;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;
using Volo.Abp.Timing;

namespace Mes.Inventories;

/// <summary>
/// 库存领域服务（M4-S2，《M4-S0-上下文装载与任务拆解.md》§3.6 五步口径 / D-M4-3 / D-M4-9）。
/// <para>
/// 四个入口：<see cref="DeductAsync"/> 领料出库、<see cref="ReceiveAsync"/> 完工入库、
/// <see cref="AdjustAsync"/> 盘点调整、<see cref="ReverseAsync"/> 红冲。
/// </para>
/// <para>
/// 并发与负库存双闸：第 1 步用 <see cref="IInventoryLedgerLockRepository"/> 做 <c>FOR UPDATE</c>
/// 行锁并读 xmin，第 4 步台账更新时 EF 以 xmin 作为并发令牌生成
/// <c>UPDATE ... WHERE id=@id AND xmin=@old</c>；领域层 <see cref="InventoryLedger.Decrease"/>
/// 与数据库 CHECK <c>chk_ledger_onhand_nonneg</c> 共同保证库存不为负。
/// </para>
/// <para>
/// 边界（D-M4-7）：本服务不访问 M3 工单表——「冲减在制品」「单据是否 Completed」均由调用方在
/// 同一 IUnitOfWork 内判定后传入，避免 M4 → M3 的反向依赖。
/// </para>
/// </summary>
public class InventoryManager : DomainService
{
    /// <summary>数量精度上限，与 on_hand_qty numeric(18,4) 对齐。</summary>
    public const int QtyScale = 4;

    private readonly IRepository<InventoryLedger, Guid> _ledgerRepository;
    private readonly IRepository<StockTransaction, Guid> _transactionRepository;
    private readonly IRepository<InboundRecord, Guid> _inboundRecordRepository;
    private readonly IRepository<OutboundRecord, Guid> _outboundRecordRepository;
    private readonly IInventoryLedgerLockRepository _ledgerLockRepository;
    private readonly DocumentNumberGenerator _documentNumberGenerator;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IClock _clock;

    public InventoryManager(
        IRepository<InventoryLedger, Guid> ledgerRepository,
        IRepository<StockTransaction, Guid> transactionRepository,
        IRepository<InboundRecord, Guid> inboundRecordRepository,
        IRepository<OutboundRecord, Guid> outboundRecordRepository,
        IInventoryLedgerLockRepository ledgerLockRepository,
        DocumentNumberGenerator documentNumberGenerator,
        IGuidGenerator guidGenerator,
        IClock clock)
    {
        _ledgerRepository = ledgerRepository;
        _transactionRepository = transactionRepository;
        _inboundRecordRepository = inboundRecordRepository;
        _outboundRecordRepository = outboundRecordRepository;
        _ledgerLockRepository = ledgerLockRepository;
        _documentNumberGenerator = documentNumberGenerator;
        _guidGenerator = guidGenerator;
        _clock = clock;
    }

    /// <summary>
    /// 领料出库（T-INV-01 / T-INV-02 / T-INV-08）。严格按 §3.6 五步执行：
    /// ① <c>SELECT ... FOR UPDATE</c> 锁台账行并读 xmin；② 可用量校验，不足即抛
    /// <see cref="MesDomainErrorCodes.Inventory.InsufficientStock"/> 且零流水落库；
    /// ③ 写 Outbound 负流水与 OutboundRecord 正记录；④ 台账扣减；
    /// ⑤ 随 UoW 提交落库（xmin 乐观校验）。
    /// </summary>
    public virtual async Task<InventoryOperationResult> DeductAsync(
        DeductInventoryInput input,
        CancellationToken cancellationToken = default)
    {
        Check.NotNull(input, nameof(input));
        ValidateQty(input.Qty, nameof(input.Qty));
        Check.NotNullOrWhiteSpace(input.ReferenceDocNo, nameof(input.ReferenceDocNo));

        var now = _clock.Now;

        // ① 行锁 + xmin
        var ledger = await LockLedgerOrThrowAsync(input.MaterialId, input.WarehouseId, cancellationToken);

        // ② 可用量校验：不足时在任何写操作之前抛出，保证零流水
        ledger.EnsureCanDeduct(input.Qty);

        // ③ 写 Outbound 负流水 + OutboundRecord 正记录（qty 恒正，D-M4-9）
        var transaction = new StockTransaction(
            _guidGenerator.Create(),
            TransactionType.Outbound,
            input.MaterialId,
            input.WarehouseId,
            -input.Qty,
            now,
            input.ReferenceDocNo,
            input.UnitCost);

        var outboundRecord = new OutboundRecord(
            _guidGenerator.Create(),
            input.TargetType,
            input.ReferenceDocNo,
            input.MaterialId,
            input.WarehouseId,
            input.Qty);

        await _transactionRepository.InsertAsync(transaction, autoSave: false, cancellationToken);
        await _outboundRecordRepository.InsertAsync(outboundRecord, autoSave: false, cancellationToken);

        // ④ 台账扣减（负库存硬约束在实体内部）
        ledger.Decrease(input.Qty, now);

        // ⑤ 更新台账，EF 一并提交并做 xmin 比对
        await SaveLedgerAsync(ledger, cancellationToken);

        return BuildResult(ledger, -input.Qty, input.ReferenceDocNo, transaction: transaction, outboundRecord: outboundRecord);
    }

    /// <summary>
    /// 完工入库（M4-S2 交付物 #2）。库存侧三步在同一 UoW 内原子完成：
    /// 入库记录 → 入库流水（qty 正）→ 台账增加；单据号由
    /// <see cref="DocumentNumberGenerator"/> 取 <c>Inbound</c> 序列（前缀 IN）。
    /// 「冲减在制品」由 M3 侧在同一 UoW 内先行执行（D-M4-7）。
    /// </summary>
    public virtual async Task<InventoryOperationResult> ReceiveAsync(
        ReceiveInventoryInput input,
        CancellationToken cancellationToken = default)
    {
        Check.NotNull(input, nameof(input));
        ValidateQty(input.Qty, nameof(input.Qty));
        Check.NotNullOrWhiteSpace(input.SourceDocNo, nameof(input.SourceDocNo));

        var now = _clock.Now;

        // 入库单号走 Inbound 序列，与工单号（WO）互不干扰
        var documentNo = await _documentNumberGenerator.GenerateInboundNoAsync(now, cancellationToken);

        var ledger = await GetOrCreateLedgerAsync(input.MaterialId, input.WarehouseId, cancellationToken);

        var inboundRecord = new InboundRecord(
            _guidGenerator.Create(),
            input.SourceType,
            input.SourceDocNo,
            input.MaterialId,
            input.WarehouseId,
            input.Qty,
            input.BatchNo);

        var transaction = new StockTransaction(
            _guidGenerator.Create(),
            TransactionType.Inbound,
            input.MaterialId,
            input.WarehouseId,
            input.Qty,
            now,
            documentNo,
            input.UnitCost);

        await _inboundRecordRepository.InsertAsync(inboundRecord, autoSave: false, cancellationToken);
        await _transactionRepository.InsertAsync(transaction, autoSave: false, cancellationToken);

        ledger.Increase(input.Qty, now);

        await SaveLedgerAsync(ledger, cancellationToken);

        return BuildResult(ledger, input.Qty, documentNo, transaction: transaction, inboundRecord: inboundRecord);
    }

    /// <summary>
    /// 盘点调整（T-INV-05 / T-INV-06）。差额 = 实盘 − 在库：
    /// 差额为 0 时不写流水、不消耗单号，直接返回当前快照；正差额写
    /// <see cref="TransactionType.Inbound"/> 流水 + <see cref="InboundSourceType.StocktakeGain"/>；
    /// 负差额写 <see cref="TransactionType.Outbound"/> 流水 + <see cref="OutboundTargetType.StocktakeLoss"/>。
    /// 流水凭证号走 <c>StockAdjust</c> 序列（SA + yyyyMMdd + 5 位，D-M4-8）。
    /// </summary>
    public virtual async Task<InventoryOperationResult> AdjustAsync(
        AdjustInventoryInput input,
        CancellationToken cancellationToken = default)
    {
        Check.NotNull(input, nameof(input));

        if (input.CountedQty < 0m || HasExcessScale(input.CountedQty))
        {
            throw new BusinessException(MesDomainErrorCodes.Inventory.InvalidAdjustQty)
                .WithData("countedQty", input.CountedQty);
        }

        var now = _clock.Now;

        // 先锁定（不存在则建账，期初视为 0），保证差额基于锁后读到的在库数量
        var ledger = await GetOrCreateLedgerAsync(input.MaterialId, input.WarehouseId, cancellationToken);

        var delta = input.CountedQty - ledger.OnHandQty;
        if (delta == 0m)
        {
            // T-INV-06：无差额 → 不落流水，返回快照
            return BuildResult(ledger, 0m, documentNo: null);
        }

        var documentNo = await _documentNumberGenerator.GenerateStockAdjustNoAsync(now, cancellationToken);

        StockTransaction transaction;
        InboundRecord? inboundRecord = null;
        OutboundRecord? outboundRecord = null;

        if (delta > 0m)
        {
            inboundRecord = new InboundRecord(
                _guidGenerator.Create(),
                InboundSourceType.StocktakeGain,
                documentNo,
                input.MaterialId,
                input.WarehouseId,
                delta);

            transaction = new StockTransaction(
                _guidGenerator.Create(),
                TransactionType.Inbound,
                input.MaterialId,
                input.WarehouseId,
                delta,
                now,
                documentNo,
                reason: input.Reason);

            await _inboundRecordRepository.InsertAsync(inboundRecord, autoSave: false, cancellationToken);
        }
        else
        {
            var lossQty = -delta;

            outboundRecord = new OutboundRecord(
                _guidGenerator.Create(),
                OutboundTargetType.StocktakeLoss,
                documentNo,
                input.MaterialId,
                input.WarehouseId,
                lossQty);

            transaction = new StockTransaction(
                _guidGenerator.Create(),
                TransactionType.Outbound,
                input.MaterialId,
                input.WarehouseId,
                -lossQty,
                now,
                documentNo,
                reason: input.Reason);

            await _outboundRecordRepository.InsertAsync(outboundRecord, autoSave: false, cancellationToken);
        }

        await _transactionRepository.InsertAsync(transaction, autoSave: false, cancellationToken);

        ledger.ApplyDelta(delta, now);

        await SaveLedgerAsync(ledger, cancellationToken);

        return BuildResult(
            ledger,
            delta,
            documentNo,
            transaction: transaction,
            inboundRecord: inboundRecord,
            outboundRecord: outboundRecord);
    }

    /// <summary>
    /// 红冲（T-INV-07，D-M4-4）。仅 <c>Completed</c> 单据可红冲；生成
    /// <see cref="TransactionType.Reversal"/> 反向流水并带 <see cref="StockTransaction.OriginalTransactionId"/>，
    /// 台账同额回退。拒绝三种情形：原流水不存在、被冲销流水本身是 Reversal（二次红冲）、
    /// 该流水已存在红冲记录。
    /// </summary>
    public virtual async Task<InventoryOperationResult> ReverseAsync(
        ReverseInventoryInput input,
        CancellationToken cancellationToken = default)
    {
        Check.NotNull(input, nameof(input));

        var original = await _transactionRepository.FindAsync(input.OriginalTransactionId, cancellationToken: cancellationToken);
        if (original == null)
        {
            throw new BusinessException(MesDomainErrorCodes.Inventory.OriginalTransactionMissing)
                .WithData("originalTransactionId", input.OriginalTransactionId);
        }

        if (original.TransactionType == TransactionType.Reversal)
        {
            throw new BusinessException(MesDomainErrorCodes.Inventory.ReversalNotAllowed)
                .WithData("originalTransactionId", original.Id)
                .WithData("transactionType", original.TransactionType.ToString())
                .WithData("reason", "already-reversal");
        }

        if (!input.SourceDocumentCompleted)
        {
            throw new BusinessException(MesDomainErrorCodes.Inventory.ReversalNotAllowed)
                .WithData("originalTransactionId", original.Id)
                .WithData("reason", "source-document-not-completed");
        }

        var reversibleGuard = await _transactionRepository.GetListAsync(
            t => t.OriginalTransactionId == original.Id,
            cancellationToken: cancellationToken);

        if (reversibleGuard.Count > 0)
        {
            throw new BusinessException(MesDomainErrorCodes.Inventory.ReversalNotAllowed)
                .WithData("originalTransactionId", original.Id)
                .WithData("reason", "already-reversed");
        }

        var now = _clock.Now;

        // 反向数量：原流水为负（出库）则红冲为正，反之亦然
        var reverseQty = -original.Qty;

        var ledger = await GetOrCreateLedgerAsync(original.MaterialId, original.WarehouseId, cancellationToken);

        var transaction = new StockTransaction(
            _guidGenerator.Create(),
            TransactionType.Reversal,
            original.MaterialId,
            original.WarehouseId,
            reverseQty,
            now,
            original.ReferenceDocNo,
            original.UnitCost,
            original.Id,
            input.Reason);

        await _transactionRepository.InsertAsync(transaction, autoSave: false, cancellationToken);

        // 台账回退；若回退会导致负数库存，实体内部抛 NegativeOnHand
        ledger.ApplyDelta(reverseQty, now);

        await SaveLedgerAsync(ledger, cancellationToken);

        return BuildResult(ledger, reverseQty, original.ReferenceDocNo, transaction: transaction);
    }

    /// <summary>锁台账行，不存在则按 §3.4 抛 <see cref="MesDomainErrorCodes.Inventory.LedgerNotFound"/>。</summary>
    protected virtual async Task<InventoryLedger> LockLedgerOrThrowAsync(
        Guid materialId,
        Guid warehouseId,
        CancellationToken cancellationToken)
    {
        var ledgerLock = await _ledgerLockRepository.LockForUpdateAsync(materialId, warehouseId, cancellationToken);

        if (ledgerLock == null)
        {
            throw new BusinessException(MesDomainErrorCodes.Inventory.LedgerNotFound)
                .WithData("materialId", materialId)
                .WithData("warehouseId", warehouseId);
        }

        return ledgerLock.Ledger;
    }

    /// <summary>
    /// 锁定台账行；行不存在时（首笔入库/盘盈）建账，期初数量为 0。
    /// 首笔并发建账由 <c>uk_ledgers_tenant_material_warehouse</c> 唯一索引兜底。
    /// </summary>
    protected virtual async Task<InventoryLedger> GetOrCreateLedgerAsync(
        Guid materialId,
        Guid warehouseId,
        CancellationToken cancellationToken)
    {
        var ledgerLock = await _ledgerLockRepository.LockForUpdateAsync(materialId, warehouseId, cancellationToken);
        if (ledgerLock != null)
        {
            return ledgerLock.Ledger;
        }

        var existing = await _ledgerRepository.GetListAsync(
            l => l.MaterialId == materialId && l.WarehouseId == warehouseId,
            cancellationToken: cancellationToken);

        var ledger = existing.FirstOrDefault();
        if (ledger != null)
        {
            return ledger;
        }

        ledger = new InventoryLedger(_guidGenerator.Create(), materialId, warehouseId);
        await _ledgerRepository.InsertAsync(ledger, autoSave: false, cancellationToken);

        return ledger;
    }

    /// <summary>
    /// 台账保存（M4-S7 修复项）：<c>xmin</c> 乐观锁版本漂移时统一转为
    /// <see cref="MesDomainErrorCodes.Inventory.ConcurrencyConflict"/>（409，本地化文案含「刷新后重试」），
    /// 避免直接透出框架默认英文乐观锁提示（D-M4-3 / 回归 3.2.6 / T-INV-04）。
    /// </summary>
    private async Task SaveLedgerAsync(InventoryLedger ledger, CancellationToken cancellationToken)
    {
        try
        {
            await _ledgerRepository.UpdateAsync(ledger, autoSave: true, cancellationToken);
        }
        catch (AbpDbConcurrencyException)
        {
            throw new BusinessException(MesDomainErrorCodes.Inventory.ConcurrencyConflict)
                .WithData("ledgerId", ledger.Id);
        }
    }

    /// <summary>数量校验：必须为正，且不得超出 numeric(18,4) 精度。</summary>
    protected virtual void ValidateQty(decimal qty, string paramName)
    {
        if (qty <= 0m || HasExcessScale(qty))
        {
            throw new BusinessException(MesDomainErrorCodes.Inventory.InvalidQty)
                .WithData("parameter", paramName)
                .WithData("qty", qty);
        }
    }

    private static bool HasExcessScale(decimal qty)
    {
        return decimal.Round(qty, QtyScale) != qty;
    }

    private static InventoryOperationResult BuildResult(
        InventoryLedger ledger,
        decimal delta,
        string? documentNo,
        StockTransaction? transaction = null,
        InboundRecord? inboundRecord = null,
        OutboundRecord? outboundRecord = null)
    {
        return new InventoryOperationResult(
            ledger.Id,
            ledger.MaterialId,
            ledger.WarehouseId,
            ledger.OnHandQty,
            ledger.ReservedQty,
            delta,
            IsChanged: delta != 0m,
            documentNo,
            transaction,
            inboundRecord,
            outboundRecord);
    }
}
