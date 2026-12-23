using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Mes.Documents;
using Mes.Inventories;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Timing;
using Xunit;

namespace Mes.M4;

/// <summary>
/// M4-S2 领域层单测（《测试策略.md》T-INV-01、02、05、06、07、08，L1/L2）。
/// 用 NSubstitute 替身隔离仓储、行锁端口与取号器，断言重点是
/// 「台账数值变化 + 落库凭证形态 + 不足时零流水」。
/// 真实并发（T-INV-03）、真实 xmin 校验与 DB CHECK 由 S3/L3 集成测试覆盖。
/// </summary>
public class InventoryManagerTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);
    private const string WorkOrderNo = "WO2026122300001";

    private readonly Guid _materialId = Guid.NewGuid();
    private readonly Guid _warehouseId = Guid.NewGuid();

    private readonly IRepository<InventoryLedger, Guid> _ledgerRepository =
        Substitute.For<IRepository<InventoryLedger, Guid>>();

    private readonly IRepository<StockTransaction, Guid> _transactionRepository =
        Substitute.For<IRepository<StockTransaction, Guid>>();

    private readonly IRepository<InboundRecord, Guid> _inboundRepository =
        Substitute.For<IRepository<InboundRecord, Guid>>();

    private readonly IRepository<OutboundRecord, Guid> _outboundRepository =
        Substitute.For<IRepository<OutboundRecord, Guid>>();

    private readonly IInventoryLedgerLockRepository _lockRepository =
        Substitute.For<IInventoryLedgerLockRepository>();

    private readonly DocumentNumberGenerator _numberGenerator;
    private readonly IGuidGenerator _guidGenerator = new TestGuidGenerator();
    private readonly IClock _clock = Substitute.For<IClock>();

    public InventoryManagerTests()
    {
        _clock.Now.Returns(Now);

        _numberGenerator = Substitute.For<DocumentNumberGenerator>(
            Substitute.For<IRepository<DocumentSequence, Guid>>(),
            Substitute.For<IDocumentSequenceStore>(),
            _clock);

        _numberGenerator
            .GenerateInboundNoAsync(Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns("IN2026122300001");

        _numberGenerator
            .GenerateStockAdjustNoAsync(Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .Returns("SA2026122300001");

        _ledgerRepository
            .GetListAsync(
                Arg.Any<Expression<Func<InventoryLedger, bool>>>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(new List<InventoryLedger>());

        _transactionRepository
            .GetListAsync(
                Arg.Any<Expression<Func<StockTransaction, bool>>>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(new List<StockTransaction>());
    }

    private InventoryManager CreateManager()
    {
        return new InventoryManager(
            _ledgerRepository,
            _transactionRepository,
            _inboundRepository,
            _outboundRepository,
            _lockRepository,
            _numberGenerator,
            _guidGenerator,
            _clock);
    }

    /// <summary>造一条在库量为 <paramref name="onHandQty"/> 的台账，并让行锁端口命中它。</summary>
    private InventoryLedger GivenLedger(decimal onHandQty, uint rowVersion = 100u)
    {
        var ledger = new InventoryLedger(Guid.NewGuid(), _materialId, _warehouseId);

        if (onHandQty > 0m)
        {
            ledger.Increase(onHandQty, Now.AddDays(-1));
        }

        _lockRepository
            .LockForUpdateAsync(_materialId, _warehouseId, Arg.Any<CancellationToken>())
            .Returns(new InventoryLedgerLock(ledger, rowVersion));

        return ledger;
    }

    // ---------- T-INV-01：领料扣减，台账减少量 = 领用量 ----------

    [Fact]
    public async Task T_INV_01_Deduct_Should_Reduce_OnHand_And_Write_Outbound_Vouchers()
    {
        var ledger = GivenLedger(100m);

        var result = await CreateManager().DeductAsync(
            new DeductInventoryInput(_materialId, _warehouseId, 30m, WorkOrderNo));

        result.OnHandQty.ShouldBe(70m);
        result.Delta.ShouldBe(-30m);
        result.IsChanged.ShouldBeTrue();
        ledger.OnHandQty.ShouldBe(70m);
        ledger.LastUpdatedTime.ShouldBe(Now);

        await _transactionRepository.Received(1).InsertAsync(
            Arg.Is<StockTransaction>(t =>
                t.TransactionType == TransactionType.Outbound &&
                t.Qty == -30m &&
                t.ReferenceDocNo == WorkOrderNo &&
                t.MaterialId == _materialId &&
                t.WarehouseId == _warehouseId),
            false,
            Arg.Any<CancellationToken>());

        await _outboundRepository.Received(1).InsertAsync(
            Arg.Is<OutboundRecord>(r =>
                r.Qty == 30m &&
                r.TargetDocNo == WorkOrderNo &&
                r.TargetType == OutboundTargetType.Production),
            false,
            Arg.Any<CancellationToken>());

        await _ledgerRepository.Received(1).UpdateAsync(ledger, true, Arg.Any<CancellationToken>());
    }

    // ---------- T-INV-01（补充）：完工入库，台账增加并取 IN 单号 ----------

    [Fact]
    public async Task T_INV_01_Receive_Should_Increase_OnHand_And_Use_Inbound_Sequence()
    {
        var ledger = GivenLedger(10m);

        var result = await CreateManager().ReceiveAsync(
            new ReceiveInventoryInput(_materialId, _warehouseId, 40m, WorkOrderNo, BatchNo: "B20261223"));

        result.OnHandQty.ShouldBe(50m);
        result.Delta.ShouldBe(40m);
        result.DocumentNo.ShouldBe("IN2026122300001");
        ledger.OnHandQty.ShouldBe(50m);

        await _inboundRepository.Received(1).InsertAsync(
            Arg.Is<InboundRecord>(r =>
                r.Qty == 40m &&
                r.SourceType == InboundSourceType.Production &&
                r.SourceDocNo == WorkOrderNo &&
                r.BatchNo == "B20261223"),
            false,
            Arg.Any<CancellationToken>());

        await _transactionRepository.Received(1).InsertAsync(
            Arg.Is<StockTransaction>(t =>
                t.TransactionType == TransactionType.Inbound &&
                t.Qty == 40m &&
                t.ReferenceDocNo == "IN2026122300001"),
            false,
            Arg.Any<CancellationToken>());
    }

    // ---------- T-INV-02：领用量 > 可用量，抛错且零流水 ----------

    [Fact]
    public async Task T_INV_02_Deduct_Over_Available_Should_Throw_Without_Any_Voucher()
    {
        GivenLedger(100m);

        var exception = await Should.ThrowAsync<BusinessException>(async () =>
            await CreateManager().DeductAsync(
                new DeductInventoryInput(_materialId, _warehouseId, 120m, WorkOrderNo)));

        exception.Code.ShouldBe(MesDomainErrorCodes.Inventory.InsufficientStock);

        await _transactionRepository.DidNotReceive().InsertAsync(
            Arg.Any<StockTransaction>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        await _outboundRepository.DidNotReceive().InsertAsync(
            Arg.Any<OutboundRecord>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        await _ledgerRepository.DidNotReceive().UpdateAsync(
            Arg.Any<InventoryLedger>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    // ---------- T-INV-05：盘点差额为正 → Inbound 流水 + StocktakeGain ----------

    [Fact]
    public async Task T_INV_05_Adjust_Gain_Should_Write_Inbound_With_StocktakeGain()
    {
        GivenLedger(100m);

        var result = await CreateManager().AdjustAsync(
            new AdjustInventoryInput(_materialId, _warehouseId, 120m));

        result.Delta.ShouldBe(20m);
        result.OnHandQty.ShouldBe(120m);
        result.DocumentNo.ShouldBe("SA2026122300001");

        await _inboundRepository.Received(1).InsertAsync(
            Arg.Is<InboundRecord>(r =>
                r.Qty == 20m &&
                r.SourceType == InboundSourceType.StocktakeGain &&
                r.SourceDocNo == "SA2026122300001"),
            false,
            Arg.Any<CancellationToken>());

        await _transactionRepository.Received(1).InsertAsync(
            Arg.Is<StockTransaction>(t =>
                t.TransactionType == TransactionType.Inbound &&
                t.Qty == 20m &&
                t.ReferenceDocNo == "SA2026122300001"),
            false,
            Arg.Any<CancellationToken>());
    }

    // ---------- T-INV-05：盘点差额为负 → Outbound 流水 + StocktakeLoss ----------

    [Fact]
    public async Task T_INV_05_Adjust_Loss_Should_Write_Outbound_With_StocktakeLoss()
    {
        GivenLedger(100m);

        var result = await CreateManager().AdjustAsync(
            new AdjustInventoryInput(_materialId, _warehouseId, 80m));

        result.Delta.ShouldBe(-20m);
        result.OnHandQty.ShouldBe(80m);

        await _outboundRepository.Received(1).InsertAsync(
            Arg.Is<OutboundRecord>(r =>
                r.Qty == 20m &&
                r.TargetType == OutboundTargetType.StocktakeLoss),
            false,
            Arg.Any<CancellationToken>());

        await _transactionRepository.Received(1).InsertAsync(
            Arg.Is<StockTransaction>(t =>
                t.TransactionType == TransactionType.Outbound &&
                t.Qty == -20m),
            false,
            Arg.Any<CancellationToken>());
    }

    // ---------- T-INV-06：差额为 0，不写流水、不取号，返回快照 ----------

    [Fact]
    public async Task T_INV_06_Adjust_With_Zero_Delta_Should_Return_Snapshot_Only()
    {
        GivenLedger(100m);

        var result = await CreateManager().AdjustAsync(
            new AdjustInventoryInput(_materialId, _warehouseId, 100m));

        result.Delta.ShouldBe(0m);
        result.IsChanged.ShouldBeFalse();
        result.OnHandQty.ShouldBe(100m);
        result.DocumentNo.ShouldBeNull();
        result.Transaction.ShouldBeNull();

        await _transactionRepository.DidNotReceive().InsertAsync(
            Arg.Any<StockTransaction>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        await _inboundRepository.DidNotReceive().InsertAsync(
            Arg.Any<InboundRecord>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        await _outboundRepository.DidNotReceive().InsertAsync(
            Arg.Any<OutboundRecord>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());

        await _numberGenerator.DidNotReceive().GenerateStockAdjustNoAsync(
            Arg.Any<DateTime?>(), Arg.Any<CancellationToken>());
    }

    // ---------- T-INV-07：红冲生成 Reversal 反向流水，台账回退 ----------

    [Fact]
    public async Task T_INV_07_Reverse_Should_Roll_Back_Ledger_With_Original_Link()
    {
        var ledger = GivenLedger(50m);

        var original = new StockTransaction(
            Guid.NewGuid(),
            TransactionType.Outbound,
            _materialId,
            _warehouseId,
            -100m,
            Now.AddHours(-1),
            WorkOrderNo);

        _transactionRepository
            .FindAsync(original.Id, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(original);

        var result = await CreateManager().ReverseAsync(
            new ReverseInventoryInput(original.Id, SourceDocumentCompleted: true));

        result.OnHandQty.ShouldBe(150m);
        result.Delta.ShouldBe(100m);
        ledger.OnHandQty.ShouldBe(150m);

        result.Transaction.ShouldNotBeNull();
        result.Transaction!.TransactionType.ShouldBe(TransactionType.Reversal);
        result.Transaction.Qty.ShouldBe(100m);
        result.Transaction.OriginalTransactionId.ShouldBe(original.Id);

        await _transactionRepository.Received(1).InsertAsync(
            Arg.Is<StockTransaction>(t =>
                t.TransactionType == TransactionType.Reversal &&
                t.OriginalTransactionId == original.Id),
            false,
            Arg.Any<CancellationToken>());
    }

    // ---------- T-INV-07：二次红冲被拒绝 ----------

    [Fact]
    public async Task T_INV_07_Reverse_Should_Reject_Reversal_Of_Reversal()
    {
        GivenLedger(50m);

        var reversal = new StockTransaction(
            Guid.NewGuid(),
            TransactionType.Reversal,
            _materialId,
            _warehouseId,
            100m,
            Now.AddHours(-1),
            WorkOrderNo,
            null,
            Guid.NewGuid());

        _transactionRepository
            .FindAsync(reversal.Id, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(reversal);

        var exception = await Should.ThrowAsync<BusinessException>(async () =>
            await CreateManager().ReverseAsync(
                new ReverseInventoryInput(reversal.Id, SourceDocumentCompleted: true)));

        exception.Code.ShouldBe(MesDomainErrorCodes.Inventory.ReversalNotAllowed);

        await _transactionRepository.DidNotReceive().InsertAsync(
            Arg.Any<StockTransaction>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    // ---------- T-INV-07：来源单据未完成不得红冲 ----------

    [Fact]
    public async Task T_INV_07_Reverse_Should_Reject_Not_Completed_Source_Document()
    {
        GivenLedger(50m);

        var original = new StockTransaction(
            Guid.NewGuid(),
            TransactionType.Inbound,
            _materialId,
            _warehouseId,
            100m,
            Now.AddHours(-1),
            WorkOrderNo);

        _transactionRepository
            .FindAsync(original.Id, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(original);

        var exception = await Should.ThrowAsync<BusinessException>(async () =>
            await CreateManager().ReverseAsync(
                new ReverseInventoryInput(original.Id, SourceDocumentCompleted: false)));

        exception.Code.ShouldBe(MesDomainErrorCodes.Inventory.ReversalNotAllowed);
    }

    // ---------- T-INV-08：扣减后为负，领域层硬拒绝且数值不变 ----------

    [Fact]
    public void T_INV_08_Ledger_Decrease_Below_Zero_Should_Be_Rejected()
    {
        var ledger = new InventoryLedger(Guid.NewGuid(), _materialId, _warehouseId);
        ledger.Increase(10m, Now);

        var exception = Should.Throw<BusinessException>(() => ledger.Decrease(11m, Now));

        exception.Code.ShouldBe(MesDomainErrorCodes.Inventory.NegativeOnHand);
        ledger.OnHandQty.ShouldBe(10m);
    }

    private sealed class TestGuidGenerator : IGuidGenerator
    {
        public Guid Create()
        {
            return Guid.NewGuid();
        }
    }
}
