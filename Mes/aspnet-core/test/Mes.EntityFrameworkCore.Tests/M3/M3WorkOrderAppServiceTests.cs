using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.EntityFrameworkCore;
using Mes.Inventories;
using Mes.Materials;
using Mes.Permissions;
using Mes.Warehouses;
using Mes.WorkOrders;
using Microsoft.AspNetCore.Authorization;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Mes.M3;

/// <summary>
/// M3-S3 应用层集成测试：工单 CRUD + release / cancel / close / issue / report / complete 六个动词端点。
/// 基于 SQLite 内存库（真实 EF Core 映射与 ABP 多租户过滤器），走
/// WorkOrderAppService → WorkOrderManager → WorkOrder 聚合 / WorkOrderStateMachine → BomExpansionService 全链路。
/// 覆盖：创建时锁定生效 BOM 版本并展开领料明细（D-M3-3）、下达时校验锁定版本仍为 Approved、
/// 首次报工自动进入 InProgress 且工时产量累加回写进度、领料数量管控、
/// 完工前置校验（领料已核销 + 产出 ≥ 95%）与态机非法流转拒绝、权限点声明。
/// 说明：单据号自增走 PostgreSQL 专用 SQL（D-M3-7：now() / IS NOT DISTINCT FROM），
/// SQLite 无法执行，故本组用例统一显式传入 OrderNo；取号规则由 Mes.Domain.Tests/M3 的
/// DocumentNumberGeneratorTests 以假存储覆盖。
/// </summary>
[Collection(MesTestConsts.CollectionDefinitionName)]
public class M3WorkOrderAppServiceTests : MesEntityFrameworkCoreTestBase
{
    private readonly IWorkOrderAppService _workOrderAppService;
    private readonly IMaterialAppService _materialAppService;
    private readonly IBomHeaderAppService _bomHeaderAppService;
    private readonly IBomLineAppService _bomLineAppService;

    public M3WorkOrderAppServiceTests()
    {
        _workOrderAppService = GetRequiredService<IWorkOrderAppService>();
        _materialAppService = GetRequiredService<IMaterialAppService>();
        _bomHeaderAppService = GetRequiredService<IBomHeaderAppService>();
        _bomLineAppService = GetRequiredService<IBomLineAppService>();
    }

    [Fact]
    public async Task Create_Should_Lock_Active_Bom_Version_And_Expand_Materials()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3IT-P-CREATE", "成品控制器");
            var child1 = await NewMaterialAsync("M3IT-C1-CREATE", "外壳组件");
            var child2 = await NewMaterialAsync("M3IT-C2-CREATE", "电机总成");

            var header = await CreateApprovedBomAsync(product.Id, new[]
            {
                (child1.Id, 1m, 0m),
                (child2.Id, 2m, 0.05m)
            });

            var created = await _workOrderAppService.CreateAsync(
                NewWorkOrder(product.Id, plannedQty: 10m, orderNo: "WO2026122100001"));

            created.Id.ShouldNotBe(Guid.Empty);
            created.OrderNo.ShouldBe("WO2026122100001");
            created.Status.ShouldBe(WorkOrderStatus.Created);
            created.BomHeaderId.ShouldBe(header.Id);
            created.BomVersionNo.ShouldBe("V1.0");
            created.ProductMaterialCode.ShouldBe("M3IT-P-CREATE");
            created.ProductMaterialName.ShouldBe("成品控制器");
            created.ProgressPercent.ShouldBe(0m);

            created.MaterialCount.ShouldBe(2);
            created.Materials.Single(x => x.MaterialId == child1.Id).RequiredQty.ShouldBe(10m);
            created.Materials.Single(x => x.MaterialId == child2.Id).RequiredQty.ShouldBe(21m);
            created.Materials.Any(x => x.MaterialCode == null).ShouldBeFalse();

            var materials = await _workOrderAppService.GetMaterialsAsync(created.Id);
            materials.Count.ShouldBe(2);
            materials.Single(x => x.MaterialId == child2.Id).MaterialName.ShouldBe("电机总成");
            materials.Single(x => x.MaterialId == child2.Id).RemainingQty.ShouldBe(21m);

            var detail = await _workOrderAppService.GetAsync(created.Id);
            detail.Id.ShouldBe(created.Id);
            detail.ReportCount.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Create_Should_Throw_NoActiveVersion_When_Bom_Is_Draft()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3IT-P-DRAFT", "成品控制器");
            var child = await NewMaterialAsync("M3IT-C-DRAFT", "外壳组件");

            var header = await _bomHeaderAppService.CreateAsync(new CreateUpdateBomHeaderDto
            {
                ProductMaterialId = product.Id,
                VersionNo = "V1.0"
            });

            await _bomLineAppService.CreateAsync(header.Id, new CreateBomLineDto
            {
                ChildMaterialId = child.Id,
                Quantity = 1m,
                BomLevel = 1
            });

            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.CreateAsync(
                    NewWorkOrder(product.Id, plannedQty: 5m, orderNo: "WO2026122100002")));

            ex.Code.ShouldBe(MesDomainErrorCodes.Bom.NoActiveVersion);
        });
    }

    [Fact]
    public async Task Create_Should_Throw_OrderNoDuplicated_When_OrderNo_Taken()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3IT-P-DUP", "成品控制器");
            var child = await NewMaterialAsync("M3IT-C-DUP", "外壳组件");
            await CreateApprovedBomAsync(product.Id, new[] { (child.Id, 1m, 0m) });

            await _workOrderAppService.CreateAsync(
                NewWorkOrder(product.Id, plannedQty: 5m, orderNo: "WO2026122100099"));

            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.CreateAsync(
                    NewWorkOrder(product.Id, plannedQty: 5m, orderNo: "WO2026122100099")));

            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.OrderNoDuplicated);
        });
    }

    [Fact]
    public async Task Release_Should_Pass_When_Bom_Still_Approved_And_Throw_When_Version_Voided()
    {
        var productId = Guid.Empty;
        var orderId = Guid.Empty;
        var headerId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3IT-P-RELEASE", "成品控制器");
            var child = await NewMaterialAsync("M3IT-C-RELEASE", "外壳组件");
            productId = product.Id;

            var header = await CreateApprovedBomAsync(product.Id, new[] { (child.Id, 1m, 0m) });
            headerId = header.Id;

            var created = await _workOrderAppService.CreateAsync(
                NewWorkOrder(productId, plannedQty: 20m, orderNo: "WO2026122100011"));
            orderId = created.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var released = await _workOrderAppService.ReleaseAsync(orderId);
            released.Status.ShouldBe(WorkOrderStatus.Released);
            released.BomHeaderId.ShouldBe(headerId);
        });

        var secondOrderId = Guid.Empty;
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _workOrderAppService.CreateAsync(
                NewWorkOrder(productId, plannedQty: 5m, orderNo: "WO2026122100012"));
            secondOrderId = created.Id;
        });

        // 锁定版本被作废
        await WithUnitOfWorkAsync(async () =>
        {
            await _bomHeaderAppService.CancelAsync(headerId);
        });

        // D-M3-3：下达时校验锁定版本仍为 Approved
        await WithUnitOfWorkAsync(async () =>
        {
            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.ReleaseAsync(secondOrderId));

            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.BomVersionObsolete);
        });

        // 已下达工单不受版本作废影响
        await WithUnitOfWorkAsync(async () =>
        {
            var stillReleased = await _workOrderAppService.GetAsync(orderId);
            stillReleased.Status.ShouldBe(WorkOrderStatus.Released);
        });
    }

    [Fact]
    public async Task Report_First_Time_Should_Enter_InProgress_And_Accumulate_Hours_Output()
    {
        var orderId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3IT-P-REPORT", "成品控制器");
            var child = await NewMaterialAsync("M3IT-C-REPORT", "外壳组件");
            await CreateApprovedBomAsync(product.Id, new[] { (child.Id, 1m, 0m) });

            var created = await _workOrderAppService.CreateAsync(
                NewWorkOrder(product.Id, plannedQty: 100m, orderNo: "WO2026122100021"));
            orderId = created.Id;

            await _workOrderAppService.ReleaseAsync(created.Id);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var reported = await _workOrderAppService.ReportAsync(orderId, new ReportWorkOrderDto
            {
                ActualHours = 8m,
                QualifiedQty = 30m,
                DefectiveQty = 2m,
                ScrapQty = 0m
            });

            // 首次报工自动由 Released 进入 InProgress
            reported.Status.ShouldBe(WorkOrderStatus.InProgress);
            reported.ActualHours.ShouldBe(8m);
            reported.ActualOutput.ShouldBe(30m);
            reported.ProgressPercent.ShouldBe(30m);
            reported.ReportCount.ShouldBe(1);
            reported.Reports.Single().ReporterId.ShouldNotBeNull();
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var reported = await _workOrderAppService.ReportAsync(orderId, new ReportWorkOrderDto
            {
                ActualHours = 4m,
                QualifiedQty = 20m,
                DefectiveQty = 1m,
                ScrapQty = 1m
            });

            reported.Status.ShouldBe(WorkOrderStatus.InProgress);
            reported.ActualHours.ShouldBe(12m);
            reported.ActualOutput.ShouldBe(50m);
            reported.ProgressPercent.ShouldBe(50m);
            reported.ReportCount.ShouldBe(2);
        });
    }

    [Fact]
    public async Task Report_Should_Throw_InvalidStateTransition_When_Order_Not_Released()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3IT-P-RPTBAD", "成品控制器");
            var child = await NewMaterialAsync("M3IT-C-RPTBAD", "外壳组件");
            await CreateApprovedBomAsync(product.Id, new[] { (child.Id, 1m, 0m) });

            var created = await _workOrderAppService.CreateAsync(
                NewWorkOrder(product.Id, plannedQty: 10m, orderNo: "WO2026122100031"));

            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.ReportAsync(created.Id, new ReportWorkOrderDto
                {
                    ActualHours = 1m,
                    QualifiedQty = 1m
                }));

            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.InvalidStateTransition);
        });
    }

    [Fact]
    public async Task Issue_Should_Accumulate_And_Reject_Over_Issue_Or_Unknown_Material()
    {
        var orderId = Guid.Empty;
        var childId = Guid.Empty;
        var warehouseId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3IT-P-ISSUE", "成品控制器");
            var child = await NewMaterialAsync("M3IT-C-ISSUE", "外壳组件");
            childId = child.Id;
            warehouseId = await NewWarehouseAsync("M3IT-WH-ISSUE", "领料仓");
            await SeedOnHandAsync(childId, warehouseId, 100m);
            await CreateApprovedBomAsync(product.Id, new[] { (child.Id, 1m, 0m) });

            var created = await _workOrderAppService.CreateAsync(
                NewWorkOrder(product.Id, plannedQty: 10m, orderNo: "WO2026122100041"));
            orderId = created.Id;

            // 未下达（Created）不允许领料。
            var draftIssueEx = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.IssueAsync(created.Id, new IssueWorkOrderDto
                {
                    Items = new List<IssueWorkOrderItemDto>
                    {
                        new() { MaterialId = childId, IssuedQty = 1m, WarehouseId = warehouseId }
                    }
                }));
            draftIssueEx.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.InvalidStateTransition);

            await _workOrderAppService.ReleaseAsync(created.Id);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var issued = await _workOrderAppService.IssueAsync(orderId, new IssueWorkOrderDto
            {
                Items = new List<IssueWorkOrderItemDto>
                {
                    new() { MaterialId = childId, IssuedQty = 4m, WarehouseId = warehouseId }
                }
            });

            var line = issued.Materials.Single();
            line.IssuedQty.ShouldBe(4m);
            line.RemainingQty.ShouldBe(6m);
            // 按 M3-S0 状态表，领料不触发流转：状态保持 Released，由首次报工进入 InProgress。
            issued.Status.ShouldBe(WorkOrderStatus.Released);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.IssueAsync(orderId, new IssueWorkOrderDto
                {
                    Items = new List<IssueWorkOrderItemDto>
                    {
                        new() { MaterialId = childId, IssuedQty = 7m }
                    }
                }));

            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.IssueQtyInvalid);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.IssueAsync(orderId, new IssueWorkOrderDto
                {
                    Items = new List<IssueWorkOrderItemDto>
                    {
                        new() { MaterialId = Guid.NewGuid(), IssuedQty = 1m }
                    }
                }));

            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.MaterialLineNotFound);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.IssueAsync(orderId, new IssueWorkOrderDto
                {
                    Items = new List<IssueWorkOrderItemDto>()
                }));

            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.IssueItemsRequired);
        });
    }

    [Fact]
    public async Task Complete_Should_Guard_Material_And_Output_Then_Close_To_Terminal()
    {
        var orderId = Guid.Empty;
        var childId = Guid.Empty;
        var warehouseId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3IT-P-COMPLETE", "成品控制器");
            var child = await NewMaterialAsync("M3IT-C-COMPLETE", "外壳组件");
            childId = child.Id;
            warehouseId = await NewWarehouseAsync("M3IT-WH-COMPLETE", "完工仓");
            await SeedOnHandAsync(childId, warehouseId, 100m);
            await CreateApprovedBomAsync(product.Id, new[] { (child.Id, 1m, 0m) });

            var created = await _workOrderAppService.CreateAsync(
                NewWorkOrder(product.Id, plannedQty: 100m, orderNo: "WO2026122100051"));
            orderId = created.Id;
            await _workOrderAppService.ReleaseAsync(created.Id);
            await _workOrderAppService.ReportAsync(created.Id, new ReportWorkOrderDto
            {
                ActualHours = 10m,
                QualifiedQty = 90m
            });
        });

        // 领料未核销优先拦截
        await WithUnitOfWorkAsync(async () =>
        {
            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.CompleteAsync(orderId, new CompleteWorkOrderDto { WarehouseId = warehouseId }));

            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.MaterialNotIssued);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _workOrderAppService.IssueAsync(orderId, new IssueWorkOrderDto
            {
                Items = new List<IssueWorkOrderItemDto> { new() { MaterialId = childId, IssuedQty = 100m, WarehouseId = warehouseId } }
            });
        });

        // 产出 90% < 95% 拒绝完工
        await WithUnitOfWorkAsync(async () =>
        {
            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.CompleteAsync(orderId, new CompleteWorkOrderDto { WarehouseId = warehouseId }));

            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.OutputBelowThreshold);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _workOrderAppService.ReportAsync(orderId, new ReportWorkOrderDto
            {
                ActualHours = 2m,
                QualifiedQty = 10m
            });

            var completed = await _workOrderAppService.CompleteAsync(orderId, new CompleteWorkOrderDto { WarehouseId = warehouseId });
            completed.Status.ShouldBe(WorkOrderStatus.Completed);
            completed.ActualOutput.ShouldBe(100m);
            completed.ProgressPercent.ShouldBe(100m);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var closed = await _workOrderAppService.CloseAsync(orderId);
            closed.Status.ShouldBe(WorkOrderStatus.Closed);

            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.CloseAsync(orderId));

            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.InvalidStateTransition);
        });
    }

    [Fact]
    public async Task Cancel_Should_Terminate_Released_Order_And_Reject_Terminal_State()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3IT-P-CANCEL", "成品控制器");
            var child = await NewMaterialAsync("M3IT-C-CANCEL", "外壳组件");
            await CreateApprovedBomAsync(product.Id, new[] { (child.Id, 1m, 0m) });

            var released = await _workOrderAppService.CreateAsync(
                NewWorkOrder(product.Id, plannedQty: 10m, orderNo: "WO2026122100061"));
            await _workOrderAppService.ReleaseAsync(released.Id);

            var cancelled = await _workOrderAppService.CancelAsync(released.Id);
            cancelled.Status.ShouldBe(WorkOrderStatus.Cancelled);

            var again = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.CancelAsync(released.Id));
            again.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.InvalidStateTransition);
        });
    }

    [Fact]
    public async Task GetList_Should_Filter_By_Status_And_Filter_And_Reject_Invalid_Sorting()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M3IT-P-LIST", "成品控制器");
            var child = await NewMaterialAsync("M3IT-C-LIST", "外壳组件");
            await CreateApprovedBomAsync(product.Id, new[] { (child.Id, 1m, 0m) });

            var first = await _workOrderAppService.CreateAsync(
                NewWorkOrder(product.Id, plannedQty: 10m, orderNo: "WO2026122100071"));
            await _workOrderAppService.CreateAsync(
                NewWorkOrder(product.Id, plannedQty: 20m, orderNo: "WO2026122100072"));
            await _workOrderAppService.ReleaseAsync(first.Id);

            var all = await _workOrderAppService.GetListAsync(new GetWorkOrdersInput { Filter = "M3IT-P-LIST" });
            all.TotalCount.ShouldBe(2);
            all.Items.Count.ShouldBe(2);

            var released = await _workOrderAppService.GetListAsync(new GetWorkOrdersInput
            {
                Status = WorkOrderStatus.Released
            });
            released.TotalCount.ShouldBe(1);
            released.Items.Single().PlannedQty.ShouldBe(10m);

            var byOrderNo = await _workOrderAppService.GetListAsync(new GetWorkOrdersInput
            {
                Filter = "WO2026122100072"
            });
            byOrderNo.TotalCount.ShouldBe(1);
            byOrderNo.Items.Single().PlannedQty.ShouldBe(20m);

            var sorted = await _workOrderAppService.GetListAsync(new GetWorkOrdersInput
            {
                Filter = "M3IT-P-LIST",
                Sorting = "plannedQty desc"
            });
            sorted.Items.First().PlannedQty.ShouldBe(20m);

            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await _workOrderAppService.GetListAsync(new GetWorkOrdersInput { Sorting = "unknownField" }));
            ex.Code.ShouldBe(MesDomainErrorCodes.Querying.InvalidSorting);
        });
    }

    [Fact]
    public void Permissions_Should_Be_Declared_On_App_Service()
    {
        MesPermissions.WorkOrders.Default.ShouldBe("Mes.WorkOrders");
        MesPermissions.WorkOrders.Manage.ShouldBe("Mes.WorkOrders.Manage");
        MesPermissions.Production.Execute.ShouldBe("Mes.Production.Execute");

        var type = typeof(WorkOrderAppService);

        GetAuthorizePolicy(type, nameof(WorkOrderAppService.GetListAsync)).ShouldBe(MesPermissions.WorkOrders.Default);
        GetAuthorizePolicy(type, nameof(WorkOrderAppService.GetAsync)).ShouldBe(MesPermissions.WorkOrders.Default);
        GetAuthorizePolicy(type, nameof(WorkOrderAppService.GetMaterialsAsync)).ShouldBe(MesPermissions.WorkOrders.Default);
        GetAuthorizePolicy(type, nameof(WorkOrderAppService.CreateAsync)).ShouldBe(MesPermissions.WorkOrders.Manage);
        GetAuthorizePolicy(type, nameof(WorkOrderAppService.ReleaseAsync)).ShouldBe(MesPermissions.WorkOrders.Manage);
        GetAuthorizePolicy(type, nameof(WorkOrderAppService.CancelAsync)).ShouldBe(MesPermissions.WorkOrders.Manage);
        GetAuthorizePolicy(type, nameof(WorkOrderAppService.CloseAsync)).ShouldBe(MesPermissions.WorkOrders.Manage);
        GetAuthorizePolicy(type, nameof(WorkOrderAppService.ReportAsync)).ShouldBe(MesPermissions.WorkOrders.Manage);
        GetAuthorizePolicy(type, nameof(WorkOrderAppService.IssueAsync)).ShouldBe(MesPermissions.Production.Execute);
        GetAuthorizePolicy(type, nameof(WorkOrderAppService.CompleteAsync)).ShouldBe(MesPermissions.Production.Execute);
    }

    /// <summary>方法级 [Authorize] 优先，缺省回落到类级声明（ABP 支持类级统一授权）。</summary>
    private static string GetAuthorizePolicy(Type type, string methodName)
    {
        var method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
        method.ShouldNotBeNull();

        var attribute = method!.GetCustomAttribute<AuthorizeAttribute>(inherit: true)
                        ?? type.GetCustomAttribute<AuthorizeAttribute>();

        attribute.ShouldNotBeNull($"方法 {methodName} 及其所在类均缺少 [Authorize] 声明");
        attribute!.Policy.ShouldNotBeNullOrEmpty($"方法 {methodName} 的 [Authorize] 未指定权限策略");

        return attribute.Policy!;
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

    /// <summary>建一张单层 BOM（草稿 → 提交 → 审批通过），返回已生效的头。</summary>
    private async Task<BomHeaderDto> CreateApprovedBomAsync(
        Guid productMaterialId,
        IEnumerable<(Guid ChildMaterialId, decimal Quantity, decimal LossRate)> lines)
    {
        var header = await _bomHeaderAppService.CreateAsync(new CreateUpdateBomHeaderDto
        {
            ProductMaterialId = productMaterialId,
            VersionNo = "V1.0"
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
        return await _bomHeaderAppService.ApproveAsync(header.Id);
    }

    private static CreateWorkOrderDto NewWorkOrder(Guid productMaterialId, decimal plannedQty, string orderNo)
    {
        return new CreateWorkOrderDto
        {
            ProductMaterialId = productMaterialId,
            PlannedQty = plannedQty,
            PlannedStartDate = new DateTime(2026, 12, 21),
            PlannedEndDate = new DateTime(2026, 12, 26),
            OrderNo = orderNo
        };
    }

    /// <summary>新建仓库（M4-S3 起领料扣减与完工入库需明确仓库，D-M4-16 / D-M4-17）。</summary>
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
}
