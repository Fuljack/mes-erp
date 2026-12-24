using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Mes.EntityFrameworkCore;
using Mes.Inventories;
using Mes.Localization;
using Mes.Materials;
using Mes.Warehouses;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Uow;
using Xunit;

namespace Mes.M4;

/// <summary>
/// M4-S6 真实并发与事务用例（《测试策略.md》T-INV-03、§5.3、M4-S6 交付物 #1/#2）。
/// <para>
/// 与 <see cref="M4InventoryAppServiceTests"/>（内存 SQLite）互补：本类跑在真实 PostgreSQL
/// （独立库 <c>mes_test</c>）上，<see cref="Inventories.InventoryLedger"/> 的行锁
/// <c>SELECT ... FOR UPDATE</c> 与 <c>xmin</c> 并发令牌才真正生效，SQLite 下这两条路径会退化。
/// </para>
/// <para>
/// 并发口径按 D-M4-3 结果导向断言：不锁定单一错误码（第二笔可能命中
/// <c>InsufficientStock</c> 或 <c>ConcurrencyConflict</c>，两者均为 409），只断言
/// 成功笔数、最终余额、失败笔零残留与中文提示可读。
/// </para>
/// </summary>
[Collection(MesTestConsts.CollectionDefinitionName)]
public class M4InventoryConcurrencyTests : MesPostgreSqlTestBase
{
    private readonly IMaterialAppService _materialAppService;
    private readonly IInventoryAppService _inventoryAppService;
    private readonly IStockTransactionAppService _stockTransactionAppService;
    private readonly IOutboundRecordAppService _outboundRecordAppService;

    public M4InventoryConcurrencyTests()
    {
        _materialAppService = GetRequiredService<IMaterialAppService>();
        _inventoryAppService = GetRequiredService<IInventoryAppService>();
        _stockTransactionAppService = GetRequiredService<IStockTransactionAppService>();
        _outboundRecordAppService = GetRequiredService<IOutboundRecordAppService>();
    }

    /// <summary>
    /// T-INV-03（L3）：两线程各领 80、库存 100 —— 仅 1 笔成功、最终 20、失败笔 409 语义且零残留。
    /// </summary>
    [Fact]
    public async Task T_INV_03_Two_Concurrent_Deducts_Should_Let_Only_One_Succeed()
    {
        var (materialId, warehouseId) = await SeedLedgerAsync(onHandQty: 100m);

        // 两线程各自独立 DI Scope + 独立事务，同时起跑，制造真实行锁竞争
        var startGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 2)
            .Select(index => DeductInOwnTransactionAsync(
                materialId,
                warehouseId,
                qty: 80m,
                referenceDocNo: $"PG-OUT{index}-{ShortToken()}",
                startGate.Task))
            .ToArray();

        startGate.SetResult(true);
        var results = await Task.WhenAll(tasks);

        results.Count(r => r.Succeeded).ShouldBe(1, $"库存 100、两笔各 80：只能有一笔成功。实际失败原因：[{DescribeFailures(results)}]");

        var failed = results.Single(r => !r.Succeeded);
        // D-M4-3：不锁定单一错误码，两个分支均为 409 语义
        failed.Code.ShouldNotBeNullOrWhiteSpace();
        new[] { MesDomainErrorCodes.Inventory.InsufficientStock, MesDomainErrorCodes.Inventory.ConcurrencyConflict }
            .ShouldContain(failed.Code!);
        LocalizedTemplate(failed.Code!).ShouldContain("重试", Case.Insensitive,
            "失败笔必须给出可读中文提示（含「刷新后重试」类文案）");

        var ledger = await GetLedgerAsync(materialId, warehouseId);
        ledger.OnHandQty.ShouldBe(20m, "最终余额必须是单笔扣减结果 20，而非 -60 或 100");

        // 只统计出库流水：seed 入库本身会写 1 条 Inbound 流水，不能拿全量条数当断言基数
        var outboundTransactions = await GetTransactionsAsync(materialId, TransactionType.Outbound);
        outboundTransactions.Count.ShouldBe(1, "失败笔不得留下任何流水");

        var outboundRecords = await _outboundRecordAppService.GetListAsync(new GetOutboundRecordsInput
        {
            MaterialId = materialId
        });
        outboundRecords.TotalCount.ShouldBe(1, "失败笔不得留下出库记录");
    }

    /// <summary>
    /// 并发不丢更新（行锁有效性）：两线程各入库 50，两笔都成功且最终 100、流水 2 条。
    /// SQLite 单连接下无法暴露「读-改-写」丢失更新，此处用真实 PG 验证。
    /// </summary>
    [Fact]
    public async Task Concurrent_Receives_Should_Not_Lose_Updates()
    {
        // 先入库 1 件把台账建出来：台账不存在时两笔并发会同时建账，
        // 由唯一索引 uk_ledgers_tenant_material_warehouse 兜底拒绝其中一笔（设计内行为），
        // 那验证的是建账唯一性而非「行锁不丢更新」，故此处预置台账。
        var (materialId, warehouseId) = await SeedLedgerAsync(onHandQty: 1m);

        var startGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 2)
            .Select(index => ReceiveInOwnTransactionAsync(
                materialId,
                warehouseId,
                qty: 50m,
                sourceDocNo: $"PG-IN{index}-{ShortToken()}",
                startGate.Task))
            .ToArray();

        startGate.SetResult(true);
        var results = await Task.WhenAll(tasks);

        results.Count(r => r.Succeeded).ShouldBe(2, $"两笔入库必须都成功。实际失败原因：[{DescribeFailures(results)}]");

        var ledger = await GetLedgerAsync(materialId, warehouseId);
        ledger.OnHandQty.ShouldBe(101m, "并发入库不得丢失更新（预置 1 + 50 + 50）");
    }

    /// <summary>
    /// M4-S6 交付物 #2：写流水后人为抛异常 —— 台账数量不变、无孤立流水（真实事务回滚）。
    /// </summary>
    [Fact]
    public async Task Deduct_Should_Rollback_Ledger_And_Vouchers_When_Transaction_Fails()
    {
        var (materialId, warehouseId) = await SeedLedgerAsync(onHandQty: 30m);

        var ex = await Should.ThrowAsync<InvalidOperationException>(async () =>
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var manager = GetRequiredService<InventoryManager>();
                await manager.DeductAsync(new DeductInventoryInput(
                    materialId,
                    warehouseId,
                    5m,
                    $"PG-RB-{ShortToken()}"));

                // 流水与台账更新已写入当前事务，此刻抛异常触发整体回滚
                throw new InvalidOperationException("人为注入的事务失败（M4-S6 回滚验证）");
            });
        });
        ex.Message.ShouldContain("人为注入");

        var ledger = await GetLedgerAsync(materialId, warehouseId);
        ledger.OnHandQty.ShouldBe(30m, "事务回滚后台账必须回到扣减前的数值");

        var outboundTransactions = await GetTransactionsAsync(materialId, TransactionType.Outbound);
        outboundTransactions.ShouldBeEmpty("回滚后不得留下孤立流水");

        var outboundRecords = await _outboundRecordAppService.GetListAsync(new GetOutboundRecordsInput
        {
            MaterialId = materialId
        });
        outboundRecords.TotalCount.ShouldBe(0, "回滚后不得留下孤立出库记录");
    }

    /// <summary>
    /// M4-S6 判定条件 ③：红冲后台账回到反向前数值，二次红冲被拒（真实 PG 行锁与唯一约束下复核）。
    /// </summary>
    [Fact]
    public async Task Reversal_Should_Restore_Ledger_And_Reject_Second_Reversal()
    {
        var (materialId, warehouseId) = await SeedLedgerAsync(onHandQty: 100m);

        Guid originalTransactionId = Guid.Empty;
        await RunInTransactionScopeAsync(async provider =>
        {
            var manager = provider.GetRequiredService<InventoryManager>();
            var result = await manager.DeductAsync(new DeductInventoryInput(
                materialId,
                warehouseId,
                80m,
                $"PG-RV-{ShortToken()}"));
            originalTransactionId = result.Transaction!.Id;
        });

        (await GetLedgerAsync(materialId, warehouseId)).OnHandQty.ShouldBe(20m, "扣减后应在库 20");

        await RunInTransactionScopeAsync(async provider =>
        {
            var manager = provider.GetRequiredService<InventoryManager>();
            var result = await manager.ReverseAsync(new ReverseInventoryInput(
                originalTransactionId,
                SourceDocumentCompleted: true,
                Reason: "M4-S6 红冲回退验证"));
            result.OnHandQty.ShouldBe(100m, "红冲后台账必须回到反向前数值");
        });

        var reversals = await GetTransactionsAsync(materialId, TransactionType.Reversal);
        reversals.Count.ShouldBe(1, "红冲应写入 1 条 Reversal 流水");

        var exception = await Should.ThrowAsync<BusinessException>(async () =>
        {
            await RunInTransactionScopeAsync(async provider =>
            {
                var manager = provider.GetRequiredService<InventoryManager>();
                await manager.ReverseAsync(new ReverseInventoryInput(
                    originalTransactionId,
                    SourceDocumentCompleted: true,
                    Reason: "二次红冲必须被拒"));
            });
        });
        exception.Code.ShouldBe(MesDomainErrorCodes.Inventory.ReversalNotAllowed);
    }

    /// <summary>
    /// M4-S6 判定条件 ⑥：全链路对账 —— 台账在库数量必须等于全部流水带符号数量之和。
    /// </summary>
    [Fact]
    public async Task Ledger_Should_Reconcile_With_Sum_Of_Transactions()
    {
        var (materialId, warehouseId) = await SeedLedgerAsync(onHandQty: 100m);

        await RunInTransactionScopeAsync(async provider =>
        {
            var manager = provider.GetRequiredService<InventoryManager>();
            await manager.DeductAsync(new DeductInventoryInput(
                materialId, warehouseId, 30m, $"PG-RC-OUT-{ShortToken()}"));
        });

        await RunInTransactionScopeAsync(async provider =>
        {
            var manager = provider.GetRequiredService<InventoryManager>();
            await manager.AdjustAsync(new AdjustInventoryInput(
                materialId, warehouseId, 90m, "M4-S6 对账验证"));
        });

        var transactions = await GetTransactionsAsync(materialId);
        var sum = transactions.Sum(x => x.Qty);

        var ledger = await GetLedgerAsync(materialId, warehouseId);
        ledger.OnHandQty.ShouldBe(90m, "预置 100 − 出库 30 + 调整 20");
        ledger.OnHandQty.ShouldBe(sum, "全链路对账失败：onHandQty 与流水累加不一致");
    }

    /// <summary>
    /// 在独立 DI Scope + 独立真实事务中执行动作并提交。
    /// 关键：动作内的服务必须从 <paramref name="action"/> 的 <c>provider</c> 解析，
    /// 与 UoW 的 ambient 作用域保持一致；混用 root provider 会让写入落在未被提交的上下文里，
    /// 表现为「无异常但数据丢失」。
    /// </summary>
    private async Task RunInTransactionScopeAsync(Func<IServiceProvider, Task> action)
    {
        using var scope = ServiceProvider.CreateScope();
        var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();

        using var uow = uowManager.Begin(new AbpUnitOfWorkOptions
        {
            IsTransactional = true,
            IsolationLevel = IsolationLevel.ReadCommitted
        });

        await action(scope.ServiceProvider);
        await uow.CompleteAsync();
    }

    /// <summary>
    /// 生成 8 位短标识。单据号受 <c>*DocNoMaxLength = 32</c> 约束
    /// （StockTransaction.ReferenceDocNo / InboundRecord.SourceDocNo / OutboundRecord.TargetDocNo），
    /// 不能直接塞 32 位 GUID。
    /// </summary>
    private static string ShortToken() => Guid.NewGuid().ToString("N").Substring(0, 8);

    /// <summary>建物料 + 仓库 + 台账（onHandQty &gt; 0 时先入库），返回主键。</summary>
    private async Task<(Guid MaterialId, Guid WarehouseId)> SeedLedgerAsync(decimal onHandQty)
    {
        var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);

        var material = await _materialAppService.CreateAsync(new CreateUpdateMaterialDto
        {
            Code = $"PG-CONC-{suffix}",
            Name = $"并发验证物料-{suffix}",
            Unit = "件",
            Spec = "HT250",
            SafetyStockQty = 0m,
            IsActive = true
        });

        Guid warehouseId = Guid.Empty;
        await RunInTransactionScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<Warehouse, Guid>>();
            var guidGenerator = provider.GetRequiredService<IGuidGenerator>();
            var warehouse = new Warehouse(guidGenerator.Create(), $"PG-WH-{suffix}", $"并发验证仓-{suffix}");
            await repository.InsertAsync(warehouse, autoSave: true);
            warehouseId = warehouse.Id;
        });

        if (onHandQty > 0m)
        {
            await RunInTransactionScopeAsync(async provider =>
            {
                var manager = provider.GetRequiredService<InventoryManager>();
                await manager.ReceiveAsync(new ReceiveInventoryInput(
                    material.Id,
                    warehouseId,
                    onHandQty,
                    $"PG-SEED-{suffix}"));
            });
        }

        if (onHandQty > 0m)
        {
            var seeded = await GetLedgerAsync(material.Id, warehouseId);
            seeded.OnHandQty.ShouldBe(onHandQty, "seed 入库未生效，后续并发断言失去意义");
        }

        return (material.Id, warehouseId);
    }

    /// <summary>在独立 Scope + 独立事务中执行领料扣减，异常转成可断言的失败结果。</summary>
    private async Task<OperationOutcome> DeductInOwnTransactionAsync(
        Guid materialId,
        Guid warehouseId,
        decimal qty,
        string referenceDocNo,
        Task startSignal)
    {
        await startSignal.ConfigureAwait(false);

        using var scope = ServiceProvider.CreateScope();
        var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();

        using var uow = uowManager.Begin(new AbpUnitOfWorkOptions
        {
            IsTransactional = true,
            IsolationLevel = IsolationLevel.ReadCommitted
        });

        try
        {
            var manager = scope.ServiceProvider.GetRequiredService<InventoryManager>();
            await manager.DeductAsync(new DeductInventoryInput(materialId, warehouseId, qty, referenceDocNo));
            await uow.CompleteAsync();
            return OperationOutcome.Success();
        }
        catch (BusinessException exception)
        {
            return OperationOutcome.Failure(exception.Code);
        }
        catch (Exception exception)
        {
            // 非业务异常也收敛为失败结果，便于断言时直接看到真实错误（例如字段超长、连接中断）
            return OperationOutcome.Failure($"{exception.GetType().Name}: {exception.Message}");
        }
    }

    /// <summary>在独立 Scope + 独立事务中执行完工入库。</summary>
    private async Task<OperationOutcome> ReceiveInOwnTransactionAsync(
        Guid materialId,
        Guid warehouseId,
        decimal qty,
        string sourceDocNo,
        Task startSignal)
    {
        await startSignal.ConfigureAwait(false);

        using var scope = ServiceProvider.CreateScope();
        var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();

        using var uow = uowManager.Begin(new AbpUnitOfWorkOptions
        {
            IsTransactional = true,
            IsolationLevel = IsolationLevel.ReadCommitted
        });

        try
        {
            var manager = scope.ServiceProvider.GetRequiredService<InventoryManager>();
            await manager.ReceiveAsync(new ReceiveInventoryInput(materialId, warehouseId, qty, sourceDocNo));
            await uow.CompleteAsync();
            return OperationOutcome.Success();
        }
        catch (BusinessException exception)
        {
            return OperationOutcome.Failure(exception.Code);
        }
        catch (Exception exception)
        {
            // 非业务异常也收敛为失败结果，便于断言时直接看到真实错误（例如字段超长、连接中断）
            return OperationOutcome.Failure($"{exception.GetType().Name}: {exception.Message}");
        }
    }

    private async Task<InventoryDto> GetLedgerAsync(Guid materialId, Guid warehouseId)
    {
        InventoryDto? ledger = null;
        await RunInTransactionScopeAsync(async provider =>
        {
            var inventoryAppService = provider.GetRequiredService<IInventoryAppService>();
            var list = await inventoryAppService.GetListAsync(new GetInventoriesInput
            {
                MaterialId = materialId,
                WarehouseId = warehouseId
            });
            list.TotalCount.ShouldBe(1);
            ledger = list.Items.Single();
        });

        return ledger!;
    }

    /// <summary>取错误码在 zh-Hans 下的中文模板，用于断言提示可读（不依赖格式化参数顺序）。</summary>
    private string LocalizedTemplate(string errorCode)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("zh-Hans");
            var localizer = GetRequiredService<IStringLocalizer<MesResource>>();
            return localizer[errorCode].Value;
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>按物料 + 类型读取流水，用于断言「失败笔/回滚不得留残留」。</summary>
    private async Task<List<StockTransaction>> GetTransactionsAsync(Guid materialId, TransactionType? type = null)
    {
        List<StockTransaction> rows = new();
        await RunInTransactionScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<StockTransaction, Guid>>();
            rows = type.HasValue
                ? await repository.GetListAsync(x => x.MaterialId == materialId && x.TransactionType == type.Value)
                : await repository.GetListAsync(x => x.MaterialId == materialId);
        });

        return rows;
    }

    private static string DescribeFailures(IEnumerable<OperationOutcome> results)
    {
        return string.Join(" | ", results.Where(r => !r.Succeeded).Select(r => r.Code));
    }

    private sealed class OperationOutcome
    {
        public bool Succeeded { get; private init; }

        public string? Code { get; private init; }

        public static OperationOutcome Success() => new() { Succeeded = true };

        public static OperationOutcome Failure(string? code) => new() { Succeeded = false, Code = code ?? string.Empty };
    }
}