using System;
using System.Linq;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.EntityFrameworkCore;
using Mes.Inventories;
using Mes.Materials;
using Mes.Warehouses;
using Mes.WorkOrders;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Mes.M3;

/// <summary>
/// M3-S6 版本锁定验证（需求文档 §12.3、D-M3-3）：
/// 工单创建时锁定生效 BOM 版本，下达后即使该产品产生并审批了新的 BOM 版本，
/// 已下达工单的 BOM 版本与领料明细也保持不变；同时验证新版本对**新建**工单正常生效，
/// 排除「版本锁定」被误实现为「BOM 不生效」的假通过。
/// 说明：单据号自增走 PostgreSQL 专用 SQL，本组用例统一显式传入 OrderNo。
/// </summary>
[Collection(MesTestConsts.CollectionDefinitionName)]
public class M3S6VersionLockTests : MesEntityFrameworkCoreTestBase
{
    private readonly IWorkOrderAppService _workOrderAppService;
    private readonly IMaterialAppService _materialAppService;
    private readonly IBomHeaderAppService _bomHeaderAppService;
    private readonly IBomLineAppService _bomLineAppService;

    public M3S6VersionLockTests()
    {
        _workOrderAppService = GetRequiredService<IWorkOrderAppService>();
        _materialAppService = GetRequiredService<IMaterialAppService>();
        _bomHeaderAppService = GetRequiredService<IBomHeaderAppService>();
        _bomLineAppService = GetRequiredService<IBomLineAppService>();
    }

    [Fact]
    public async Task Released_Order_Should_Keep_Locked_Bom_Version_After_New_Bom_Version_Approved()
    {
        Guid releasedOrderId = Guid.Empty;
        Guid v1HeaderId = Guid.Empty;
        Guid childAId = Guid.Empty;
        Guid childBId = Guid.Empty;
        Guid childCId = Guid.Empty;
        Guid seedWarehouseId = Guid.Empty;
        Guid productId = Guid.Empty;
        Guid v2HeaderId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3S6-P-LOCK", "版本锁定成品");
            var childA = await NewMaterialAsync("M3S6-A-LOCK", "子件A");
            var childB = await NewMaterialAsync("M3S6-B-LOCK", "子件B");
            var childC = await NewMaterialAsync("M3S6-C-LOCK", "子件C");
            childAId = childA.Id;
            childBId = childB.Id;
            childCId = childC.Id;
            productId = product.Id;

            // V1.0：A×1、B×2（损耗 5%），审批生效
            var v1 = await CreateBomAsync(product.Id, "V1.0", new[]
            {
                (childA.Id, 1m, 0m),
                (childB.Id, 2m, 0.05m)
            });
            v1HeaderId = v1.Id;
            v1.Status.ShouldBe(DocumentStatus.Approved);

            var created = await _workOrderAppService.CreateAsync(
                NewWorkOrder(product.Id, plannedQty: 10m, orderNo: "WO2026122200101"));

            created.BomHeaderId.ShouldBe(v1HeaderId);
            created.BomVersionNo.ShouldBe("V1.0");
            created.Materials.Single(x => x.MaterialId == childA.Id).RequiredQty.ShouldBe(10m);
            created.Materials.Single(x => x.MaterialId == childB.Id).RequiredQty.ShouldBe(21m);

            var released = await _workOrderAppService.ReleaseAsync(created.Id);
            released.Status.ShouldBe(WorkOrderStatus.Released);
            released.BomHeaderId.ShouldBe(v1HeaderId);
            releasedOrderId = created.Id;

            // V2.0：结构整体变更（A 用量 3 倍、去掉 B、新增 C）
            // D-M2-3 同产品仅允许一条 Approved，故换版须先作废 V1.0，再审批 V2.0
            var v2 = await CreateBomAsync(product.Id, "V2.0", new[]
            {
                (childA.Id, 3m, 0m),
                (childC.Id, 1m, 0m)
            }, approve: false);
            v2.Status.ShouldBe(DocumentStatus.PendingApproval);
            v2HeaderId = v2.Id;

            var voidedV1 = await _bomHeaderAppService.CancelAsync(v1HeaderId);
            voidedV1.Status.ShouldBe(DocumentStatus.Voided);

            var approvedV2 = await _bomHeaderAppService.ApproveAsync(v2.Id);
            approvedV2.Id.ShouldNotBe(v1HeaderId);
            approvedV2.Status.ShouldBe(DocumentStatus.Approved);

            // 已下达工单：版本与明细均不受影响
            var afterChange = await _workOrderAppService.GetAsync(releasedOrderId);
            afterChange.BomHeaderId.ShouldBe(v1HeaderId);
            afterChange.BomVersionNo.ShouldBe("V1.0");
            afterChange.Status.ShouldBe(WorkOrderStatus.Released);
            afterChange.MaterialCount.ShouldBe(2);
            afterChange.Materials.Single(x => x.MaterialId == childAId).RequiredQty.ShouldBe(10m);
            afterChange.Materials.Single(x => x.MaterialId == childBId).RequiredQty.ShouldBe(21m);
            afterChange.Materials.Any(x => x.MaterialId == childCId).ShouldBeFalse();

            var materialsAfterChange = await _workOrderAppService.GetMaterialsAsync(releasedOrderId);
            materialsAfterChange.Count.ShouldBe(2);
            materialsAfterChange.Single(x => x.MaterialId == childAId).RequiredQty.ShouldBe(10m);
            materialsAfterChange.Single(x => x.MaterialId == childBId).RemainingQty.ShouldBe(21m);
            materialsAfterChange.Any(x => x.MaterialId == childCId).ShouldBeFalse();

        });

        // 领料段单独起 UoW：种子台账须先提交，避免与 DeductAsync 内部的台账跟踪实例冲突
        await WithUnitOfWorkAsync(async () =>
        {
            // 已下达工单仍可正常领料（不被新版本牵动数量口径）
            // M4-S3 起领料在同一 UoW 内扣库存（D-M4-16 口径 C），故需先备货仓与库存
            seedWarehouseId = await NewWarehouseAsync("M3S6-WH-01", "版本锁定一号仓");
            await SeedOnHandAsync(childBId, seedWarehouseId, 25m);

            var issued = await _workOrderAppService.IssueAsync(releasedOrderId, new IssueWorkOrderDto
            {
                Items =
                {
                    new IssueWorkOrderItemDto
                    {
                        MaterialId = childBId,
                        IssuedQty = 21m,
                        WarehouseId = seedWarehouseId
                    }
                }
            });
            issued.Materials.Single(x => x.MaterialId == childBId).IssuedQty.ShouldBe(21m);
            issued.Materials.Single(x => x.MaterialId == childBId).RemainingQty.ShouldBe(0m);

            // 新版本对新建工单正常生效（证明确实换版，只是旧单锁定）
            var fresh = await _workOrderAppService.CreateAsync(
                NewWorkOrder(productId, plannedQty: 5m, orderNo: "WO2026122200102"));
            fresh.BomHeaderId.ShouldBe(v2HeaderId);
            fresh.BomVersionNo.ShouldBe("V2.0");
            fresh.MaterialCount.ShouldBe(2);
            fresh.Materials.Single(x => x.MaterialId == childAId).RequiredQty.ShouldBe(15m);
            fresh.Materials.Single(x => x.MaterialId == childCId).RequiredQty.ShouldBe(5m);
            fresh.Materials.Any(x => x.MaterialId == childBId).ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Locked_Bom_Version_Should_Be_Rejected_When_It_Is_Voided_Before_Release()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3S6-P-VOID", "作废版本成品");
            var child = await NewMaterialAsync("M3S6-C-VOID", "子件");

            var v1 = await CreateBomAsync(product.Id, "V1.0", new[] { (child.Id, 1m, 0m) });

            var created = await _workOrderAppService.CreateAsync(
                NewWorkOrder(product.Id, plannedQty: 3m, orderNo: "WO2026122200103"));
            created.BomHeaderId.ShouldBe(v1.Id);

            // 锁定版本被作废 → 不得下达（D-M3-3：下达时校验锁定版本仍为 Approved）
            await _bomHeaderAppService.CancelAsync(v1.Id);

            var ex = await Should.ThrowAsync<Volo.Abp.BusinessException>(async () =>
                await _workOrderAppService.ReleaseAsync(created.Id));
            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.BomVersionObsolete);

            var detail = await _workOrderAppService.GetAsync(created.Id);
            detail.Status.ShouldBe(WorkOrderStatus.Created);
            detail.BomHeaderId.ShouldBe(v1.Id);
        });
    }

    private async Task<MaterialDto> NewMaterialAsync(string code, string name)
    {
        return await _materialAppService.CreateAsync(new CreateUpdateMaterialDto
        {
            Code = code,
            Name = name,
            Unit = "件",
            Spec = "HT250",
            SafetyStockQty = 0m,
            IsActive = true
        });
    }

    private async Task<BomHeaderDto> CreateBomAsync(
        Guid productMaterialId,
        string versionNo,
        (Guid ChildMaterialId, decimal Quantity, decimal LossRate)[] lines,
        bool approve = true)
    {
        var header = await _bomHeaderAppService.CreateAsync(new CreateUpdateBomHeaderDto
        {
            ProductMaterialId = productMaterialId,
            VersionNo = versionNo
        });

        foreach (var line in lines)
        {
            await _bomLineAppService.CreateAsync(header.Id, new CreateBomLineDto
            {
                ChildMaterialId = line.ChildMaterialId,
                Quantity = line.Quantity,
                LossRate = line.LossRate,
                BomLevel = 1
            });
        }

        await _bomHeaderAppService.SubmitAsync(header.Id);

        if (!approve)
        {
            return await _bomHeaderAppService.GetAsync(header.Id);
        }

        return await _bomHeaderAppService.ApproveAsync(header.Id);
    }

    /// <summary>新建仓库（M4-S3 起领料扣减需明确仓库，D-M4-16）。</summary>
    private async Task<Guid> NewWarehouseAsync(string code, string name)
    {
        var repository = GetRequiredService<IRepository<Warehouse, Guid>>();
        var warehouse = new Warehouse(GetRequiredService<Volo.Abp.Guids.IGuidGenerator>().Create(), code, name);
        await repository.InsertAsync(warehouse, autoSave: true);
        return warehouse.Id;
    }

    /// <summary>
    /// 预置期初库存：直接建台账行（不走 <c>InventoryManager.ReceiveAsync</c>，
    /// 因其取号依赖 PostgreSQL 序列 SQL，SQLite 内存库无法执行，见 D-M3-7）。
    /// </summary>
    private async Task SeedOnHandAsync(Guid materialId, Guid warehouseId, decimal qty)
    {
        var repository = GetRequiredService<IRepository<InventoryLedger, Guid>>();
        var ledger = new InventoryLedger(GetRequiredService<Volo.Abp.Guids.IGuidGenerator>().Create(), materialId, warehouseId);
        ledger.Increase(qty, DateTime.UtcNow);
        await repository.InsertAsync(ledger, autoSave: true);
    }

    private static CreateWorkOrderDto NewWorkOrder(Guid productMaterialId, decimal plannedQty, string orderNo)
    {
        return new CreateWorkOrderDto
        {
            ProductMaterialId = productMaterialId,
            PlannedQty = plannedQty,
            PlannedStartDate = new DateTime(2026, 12, 22),
            PlannedEndDate = new DateTime(2026, 12, 27),
            OrderNo = orderNo
        };
    }
}
