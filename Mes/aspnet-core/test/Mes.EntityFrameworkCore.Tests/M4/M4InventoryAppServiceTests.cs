using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Mes.EntityFrameworkCore;
using Mes.Inventories;
using Mes.Materials;
using Mes.Permissions;
using Mes.Warehouses;
using Microsoft.AspNetCore.Authorization;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Xunit;

namespace Mes.M4;

/// <summary>
/// M4-S3 应用层集成测试：台账查询、流水查询、出入库记录查询、盘点调整。
/// 基于 SQLite 内存库（真实 EF Core 映射 + ABP 多租户过滤器），走
/// InventoryAppService / StockTransactionAppService / InboundRecordAppService /
/// OutboundRecordAppService → InventoryMappingHelper → InventoryManager 全链路。
/// 覆盖 T-INV-03（台账筛选与冗余字段补齐）、T-INV-04（流水筛选与默认倒序）、
/// T-INV-05（盘点调整差额落账与零差额不出流水）、T-INV-07（四位小数口径一致，L3）。
/// 单据取号在测试中由 InMemoryDocumentSequenceStore 承接（生产实现依赖 PostgreSQL 专用 SQL，D-M3-7）。
/// </summary>
[Collection(MesTestConsts.CollectionDefinitionName)]
public class M4InventoryAppServiceTests : MesEntityFrameworkCoreTestBase
{
    private readonly IInventoryAppService _inventoryAppService;
    private readonly IStockTransactionAppService _stockTransactionAppService;
    private readonly IInboundRecordAppService _inboundRecordAppService;
    private readonly IOutboundRecordAppService _outboundRecordAppService;
    private readonly IMaterialAppService _materialAppService;
    private readonly InventoryManager _inventoryManager;

    public M4InventoryAppServiceTests()
    {
        _inventoryAppService = GetRequiredService<IInventoryAppService>();
        _stockTransactionAppService = GetRequiredService<IStockTransactionAppService>();
        _inboundRecordAppService = GetRequiredService<IInboundRecordAppService>();
        _outboundRecordAppService = GetRequiredService<IOutboundRecordAppService>();
        _materialAppService = GetRequiredService<IMaterialAppService>();
        _inventoryManager = GetRequiredService<InventoryManager>();
    }

    [Fact]
    public async Task GetInventories_Should_Filter_By_Material_And_Warehouse_And_Fill_Redundant_Fields()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var warehouseA = await NewWarehouseAsync("M4IT-WH-A", "一号原料仓");
            var warehouseB = await NewWarehouseAsync("M4IT-WH-B", "二号成品仓");
            var materialA = await NewMaterialAsync("M4IT-INV-A", "轴承套", safetyStockQty: 2m);
            var materialB = await NewMaterialAsync("M4IT-INV-B", "密封圈", safetyStockQty: 2m);

            await ReceiveAsync(materialA.Id, warehouseA, 10m, "IN-M4IT-0001");
            await ReceiveAsync(materialA.Id, warehouseB, 4m, "IN-M4IT-0002");
            await ReceiveAsync(materialB.Id, warehouseB, 6m, "IN-M4IT-0003");

            var byMaterial = await _inventoryAppService.GetListAsync(new GetInventoriesInput
            {
                MaterialId = materialA.Id
            });
            byMaterial.TotalCount.ShouldBe(2);
            byMaterial.Items.All(x => x.MaterialId == materialA.Id).ShouldBeTrue();

            var byWarehouse = await _inventoryAppService.GetListAsync(new GetInventoriesInput
            {
                WarehouseId = warehouseB
            });
            byWarehouse.TotalCount.ShouldBe(2);

            var single = byWarehouse.Items.Single(x => x.MaterialId == materialA.Id);
            single.MaterialCode.ShouldBe("M4IT-INV-A");
            single.MaterialName.ShouldBe("轴承套");
            single.MaterialUnit.ShouldBe("件");
            single.WarehouseName.ShouldBe("二号成品仓");
            single.OnHandQty.ShouldBe(4m);
            single.ReservedQty.ShouldBe(0m);
            single.AvailableQty.ShouldBe(4m);
            single.SafetyStockQty.ShouldBe(2m);
            single.IsBelowSafetyStock.ShouldBeFalse();

            var sorted = await _inventoryAppService.GetListAsync(new GetInventoriesInput
            {
                WarehouseId = warehouseB,
                Sorting = "onHandQty desc",
                MaxResultCount = 1
            });
            sorted.TotalCount.ShouldBe(2);
            sorted.Items.Count.ShouldBe(1);
            sorted.Items.Single().MaterialId.ShouldBe(materialB.Id);

            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _inventoryAppService.GetListAsync(new GetInventoriesInput { Sorting = "unknownField" }));
            ex.Code.ShouldBe(MesDomainErrorCodes.Querying.InvalidSorting);
        });
    }

    [Fact]
    public async Task GetInventories_Should_Filter_BelowSafetyStock_On_Database_Side()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var warehouse = await NewWarehouseAsync("M4IT-WH-SAFE", "安全库存仓");
            var low = await NewMaterialAsync("M4IT-SAFE-LOW", "低库存件", safetyStockQty: 10m);
            var enough = await NewMaterialAsync("M4IT-SAFE-OK", "充足件", safetyStockQty: 3m);

            await ReceiveAsync(low.Id, warehouse, 5m, "IN-M4IT-SAFE1");
            await ReceiveAsync(enough.Id, warehouse, 8m, "IN-M4IT-SAFE2");

            var below = await _inventoryAppService.GetListAsync(new GetInventoriesInput
            {
                WarehouseId = warehouse,
                BelowSafetyStock = true
            });
            below.TotalCount.ShouldBe(1);
            below.Items.Single().MaterialId.ShouldBe(low.Id);
            below.Items.Single().IsBelowSafetyStock.ShouldBeTrue();

            var all = await _inventoryAppService.GetListAsync(new GetInventoriesInput
            {
                WarehouseId = warehouse,
                BelowSafetyStock = false
            });
            all.TotalCount.ShouldBe(2);
        });
    }

    [Fact]
    public async Task GetStockTransactions_Should_Filter_And_Sort_By_CreateTime_Desc_By_Default()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var warehouse = await NewWarehouseAsync("M4IT-WH-TX", "流水仓");
            var material = await NewMaterialAsync("M4IT-TX-A", "流水物料");

            await ReceiveAsync(material.Id, warehouse, 20m, "IN-M4IT-TX001");
            await DeductAsync(material.Id, warehouse, 6m, "WO-M4IT-TX001");
            await ReceiveAsync(material.Id, warehouse, 9m, "IN-M4IT-TX002");

            var all = await _stockTransactionAppService.GetListAsync(new GetStockTransactionsInput
            {
                MaterialId = material.Id
            });
            all.TotalCount.ShouldBe(3);
            all.Items.Select(x => x.CreateTime).ShouldBe(
                all.Items.Select(x => x.CreateTime).OrderByDescending(x => x),
                "缺省排序必须为发生时间倒序");

            var inboundOnly = await _stockTransactionAppService.GetListAsync(new GetStockTransactionsInput
            {
                MaterialId = material.Id,
                Type = TransactionType.Inbound
            });
            inboundOnly.TotalCount.ShouldBe(2);
            inboundOnly.Items.All(x => x.TransactionType == TransactionType.Inbound).ShouldBeTrue();

            var byDocNo = await _stockTransactionAppService.GetListAsync(new GetStockTransactionsInput
            {
                ReferenceDocNo = "WO-M4IT-TX001"
            });
            byDocNo.TotalCount.ShouldBe(1);
            byDocNo.Items.Single().Qty.ShouldBe(-6m);
            byDocNo.Items.Single().TransactionType.ShouldBe(TransactionType.Outbound);
            byDocNo.Items.Single().MaterialCode.ShouldBe("M4IT-TX-A");
            byDocNo.Items.Single().WarehouseName.ShouldBe("流水仓");

            var inRange = await _stockTransactionAppService.GetListAsync(new GetStockTransactionsInput
            {
                MaterialId = material.Id,
                CreateTimeFrom = DateTime.Now.AddHours(-2),
                CreateTimeTo = DateTime.Now.AddHours(2)
            });
            inRange.TotalCount.ShouldBe(3);

            var outOfRange = await _stockTransactionAppService.GetListAsync(new GetStockTransactionsInput
            {
                MaterialId = material.Id,
                CreateTimeFrom = DateTime.Now.AddHours(2),
                CreateTimeTo = DateTime.Now.AddHours(4)
            });
            outOfRange.TotalCount.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Inbound_And_Outbound_Record_Services_Should_Page_And_Filter()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var warehouse = await NewWarehouseAsync("M4IT-WH-REC", "记录仓");
            var material = await NewMaterialAsync("M4IT-REC-A", "记录物料");

            await ReceiveAsync(material.Id, warehouse, 15m, "IN-M4IT-REC001");
            await DeductAsync(material.Id, warehouse, 5m, "WO-M4IT-REC001");

            var inbound = await _inboundRecordAppService.GetListAsync(new GetInboundRecordsInput
            {
                MaterialId = material.Id
            });
            inbound.TotalCount.ShouldBe(1);
            inbound.Items.Single().SourceType.ShouldBe(InboundSourceType.Production);
            inbound.Items.Single().SourceDocNo.ShouldBe("IN-M4IT-REC001");
            inbound.Items.Single().Qty.ShouldBe(15m);
            inbound.Items.Single().MaterialCode.ShouldBe("M4IT-REC-A");
            inbound.Items.Single().WarehouseName.ShouldBe("记录仓");

            var outbound = await _outboundRecordAppService.GetListAsync(new GetOutboundRecordsInput
            {
                TargetDocNo = "WO-M4IT-REC001"
            });
            outbound.TotalCount.ShouldBe(1);
            outbound.Items.Single().TargetType.ShouldBe(OutboundTargetType.Production);
            outbound.Items.Single().TargetDocNo.ShouldBe("WO-M4IT-REC001");
            outbound.Items.Single().Qty.ShouldBe(5m);
        });
    }

    [Fact]
    public async Task Adjust_Should_Post_Transactions_For_Excess_And_Shortage_And_Skip_On_No_Difference()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var warehouse = await NewWarehouseAsync("M4IT-WH-ADJ", "盘点仓");
            var material = await NewMaterialAsync("M4IT-ADJ-A", "盘点物料");

            await ReceiveAsync(material.Id, warehouse, 10m, "IN-M4IT-ADJ001");

            var surplus = await _stockTransactionAppService.AdjustAsync(new StockAdjustInput
            {
                MaterialId = material.Id,
                WarehouseId = warehouse,
                CountedQty = 12.5m,
                Reason = "盘盈"
            });
            surplus.IsChanged.ShouldBeTrue();
            surplus.Delta.ShouldBe(2.5m);
            surplus.OnHandQty.ShouldBe(12.5m);
            surplus.AvailableQty.ShouldBe(12.5m);
            surplus.DocumentNo.ShouldNotBeNullOrWhiteSpace();
            surplus.TransactionId.ShouldNotBeNull();
            surplus.Message.ShouldBeNull();

            var shortage = await _stockTransactionAppService.AdjustAsync(new StockAdjustInput
            {
                MaterialId = material.Id,
                WarehouseId = warehouse,
                CountedQty = 11m,
                Reason = "盘亏"
            });
            shortage.IsChanged.ShouldBeTrue();
            shortage.Delta.ShouldBe(-1.5m);
            shortage.OnHandQty.ShouldBe(11m);

            var noDifference = await _stockTransactionAppService.AdjustAsync(new StockAdjustInput
            {
                MaterialId = material.Id,
                WarehouseId = warehouse,
                CountedQty = 11m
            });
            noDifference.IsChanged.ShouldBeFalse();
            noDifference.Delta.ShouldBe(0m);
            noDifference.TransactionId.ShouldBeNull();
            noDifference.DocumentNo.ShouldBeNull();
            noDifference.Message.ShouldNotBeNullOrWhiteSpace();
            noDifference.OnHandQty.ShouldBe(11m);

            var adjusted = await _stockTransactionAppService.GetListAsync(new GetStockTransactionsInput
            {
                MaterialId = material.Id,
                Type = TransactionType.Inbound
            });
            adjusted.Items.Count(x => x.ReferenceDocNo != null && x.ReferenceDocNo.StartsWith("SA", StringComparison.OrdinalIgnoreCase))
                .ShouldBe(1);

            // 回归 4.9：盘点调整填写的原因可在流水中查看
            adjusted.Items.Single(x => x.ReferenceDocNo != null && x.ReferenceDocNo.StartsWith("SA", StringComparison.OrdinalIgnoreCase))
                .Reason.ShouldBe("盘盈");

            var adjustments = await _stockTransactionAppService.GetListAsync(new GetStockTransactionsInput
            {
                MaterialId = material.Id
            });
            adjustments.Items.Single(x => x.TransactionType == TransactionType.Outbound && x.ReferenceDocNo != null
                    && x.ReferenceDocNo.StartsWith("SA", StringComparison.OrdinalIgnoreCase))
                .Reason.ShouldBe("盘亏");
            adjustments.Items.Where(x => x.ReferenceDocNo != null && x.ReferenceDocNo.StartsWith("IN-", StringComparison.OrdinalIgnoreCase))
                .ShouldAllBe(x => x.Reason == null);

            var ledger = await _inventoryAppService.GetListAsync(new GetInventoriesInput { MaterialId = material.Id });
            ledger.TotalCount.ShouldBe(1);
            ledger.Items.Single().OnHandQty.ShouldBe(11m);
        });
    }

    [Fact]
    public async Task Decimal_Qty_Should_Stay_Consistent_At_Four_Decimal_Places()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var warehouse = await NewWarehouseAsync("M4IT-WH-DEC", "小数仓");
            var material = await NewMaterialAsync("M4IT-DEC-A", "高精度物料");

            await ReceiveAsync(material.Id, warehouse, 1.2345m, "IN-M4IT-DEC001");
            await ReceiveAsync(material.Id, warehouse, 0.0001m, "IN-M4IT-DEC002");

            var ledger = await _inventoryAppService.GetListAsync(new GetInventoriesInput { MaterialId = material.Id });
            var row = ledger.Items.Single();
            row.OnHandQty.ShouldBe(1.2346m);
            row.AvailableQty.ShouldBe(1.2346m);

            var transactions = await _stockTransactionAppService.GetListAsync(new GetStockTransactionsInput
            {
                MaterialId = material.Id
            });
            transactions.Items.Sum(x => x.Qty).ShouldBe(row.OnHandQty);
            transactions.Items.Select(x => x.Qty).OrderBy(x => x)
                .ShouldBe(new[] { 0.0001m, 1.2345m });
        });
    }

    [Fact]
    public void Permissions_Should_Be_Declared_For_Inventory_Services()
    {
        MesPermissions.Inventories.Default.ShouldBe("Mes.Inventories");
        MesPermissions.Inventories.Adjust.ShouldBe("Mes.Inventories.Adjust");

        GetAuthorizePolicy(typeof(InventoryAppService), nameof(InventoryAppService.GetListAsync))
            .ShouldBe(MesPermissions.Inventories.Default);
        GetAuthorizePolicy(typeof(InboundRecordAppService), nameof(InboundRecordAppService.GetListAsync))
            .ShouldBe(MesPermissions.Inventories.Default);
        GetAuthorizePolicy(typeof(OutboundRecordAppService), nameof(OutboundRecordAppService.GetListAsync))
            .ShouldBe(MesPermissions.Inventories.Default);
        GetAuthorizePolicy(typeof(StockTransactionAppService), nameof(StockTransactionAppService.GetListAsync))
            .ShouldBe(MesPermissions.Inventories.Default);
        GetAuthorizePolicy(typeof(StockTransactionAppService), nameof(StockTransactionAppService.AdjustAsync))
            .ShouldBe(MesPermissions.Inventories.Adjust);
    }

    /// <summary>方法级 [Authorize] 优先，缺省回落到类级声明（ABP 支持类级统一授权）。</summary>
    private static string GetAuthorizePolicy(Type type, string methodName)
    {
        var method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
        method.ShouldNotBeNull();

        var attribute = method!.GetCustomAttribute<AuthorizeAttribute>(inherit: true)
                        ?? type.GetCustomAttribute<AuthorizeAttribute>();

        attribute.ShouldNotBeNull($"方法 {methodName} 及其所在类均缺少 [Authorize] 声明");
        attribute!.Policy.ShouldNotBeNullOrEmpty($"方法 {methodName} 的 [Authorize] 未指定策略");

        return attribute.Policy!;
    }

    private async Task<MaterialDto> NewMaterialAsync(string code, string name, decimal safetyStockQty = 0m)
    {
        return await _materialAppService.CreateAsync(new CreateUpdateMaterialDto
        {
            Code = code,
            Name = name,
            Unit = "件",
            Spec = "HT250",
            SafetyStockQty = safetyStockQty,
            IsActive = true
        });
    }

    private async Task<Guid> NewWarehouseAsync(string code, string name)
    {
        var repository = GetRequiredService<IRepository<Warehouse, Guid>>();
        var warehouse = new Warehouse(GetRequiredService<IGuidGenerator>().Create(), code, name);
        await repository.InsertAsync(warehouse, autoSave: true);
        return warehouse.Id;
    }

    private async Task ReceiveAsync(Guid materialId, Guid warehouseId, decimal qty, string sourceDocNo)
    {
        await _inventoryManager.ReceiveAsync(new ReceiveInventoryInput(
            materialId,
            warehouseId,
            qty,
            sourceDocNo));
    }

    private async Task DeductAsync(Guid materialId, Guid warehouseId, decimal qty, string referenceDocNo)
    {
        await _inventoryManager.DeductAsync(new DeductInventoryInput(
            materialId,
            warehouseId,
            qty,
            referenceDocNo));
    }
}
