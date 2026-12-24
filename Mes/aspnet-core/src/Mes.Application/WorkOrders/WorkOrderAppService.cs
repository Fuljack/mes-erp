using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.Inventories;
using Mes.Materials;
using Mes.ProductionLines;
using Mes.ProcessRoutes;
using Mes.Warehouses;
using Mes.Common;
using Mes.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Mes.WorkOrders;

/// <summary>
/// 生产工单应用服务（M3-S3）。
/// 职责边界：本层只做编排与校验，状态流转与数量规则全部由 <see cref="WorkOrderManager"/>
/// 与 <see cref="WorkOrderStateMachine"/> 承担，库存扣减与入库记账按 D-M3-4 留给 M4 阶段。
/// 端点：列表 / 详情 / 领料明细查询 + CRUD 创建 + release / cancel / close / issue / report / complete 六个动词。
/// </summary>
/// <remarks>
/// 关闭 ABP 自动 API 控制器：工单端点由 <c>Mes.HttpApi/Controllers/WorkOrdersController</c> 显式承载
/// （路径前缀与动词子路径需按 API规范.md §8.3 冻结口径固定），与 BOM 明细、工序明细保持一致。
/// </remarks>
[RemoteService(IsEnabled = false)]
[Authorize(MesPermissions.WorkOrders.Default)]
public class WorkOrderAppService : MesAppService, IWorkOrderAppService
{
    private readonly IRepository<WorkOrder, Guid> _workOrderRepository;
    private readonly IRepository<Material, Guid> _materialRepository;
    private readonly IRepository<ProductionLine, Guid> _productionLineRepository;
    private readonly IRepository<ProcessRoute, Guid> _processRouteRepository;
    private readonly IRepository<BomHeader, Guid> _bomHeaderRepository;
    private readonly IRepository<Warehouse, Guid> _warehouseRepository;
    private readonly WorkOrderManager _workOrderManager;
    private readonly InventoryManager _inventoryManager;
    private readonly MesApplicationMappers _mappers;

    public WorkOrderAppService(
        IRepository<WorkOrder, Guid> workOrderRepository,
        IRepository<Material, Guid> materialRepository,
        IRepository<ProductionLine, Guid> productionLineRepository,
        IRepository<ProcessRoute, Guid> processRouteRepository,
        IRepository<BomHeader, Guid> bomHeaderRepository,
        IRepository<Warehouse, Guid> warehouseRepository,
        WorkOrderManager workOrderManager,
        InventoryManager inventoryManager,
        MesApplicationMappers mappers)
    {
        _workOrderRepository = workOrderRepository;
        _materialRepository = materialRepository;
        _productionLineRepository = productionLineRepository;
        _processRouteRepository = processRouteRepository;
        _bomHeaderRepository = bomHeaderRepository;
        _warehouseRepository = warehouseRepository;
        _workOrderManager = workOrderManager;
        _inventoryManager = inventoryManager;
        _mappers = mappers;
    }

    /// <summary>
    /// 工单分页列表。支持按工单号 / 产品物料编码名称模糊过滤、按状态与产线精确过滤、
    /// 按计划开始日期区间过滤；排序字段白名单见 <see cref="ApplySorting"/>，缺省按创建时间倒序。
    /// </summary>
    public virtual async Task<PagedResultDto<WorkOrderDto>> GetListAsync(GetWorkOrdersInput input)
    {
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);
        var query = await _workOrderRepository.GetQueryableAsync();

        var filter = MesQuerying.NormalizeFilter(input.Filter);
        if (filter != null)
        {
            var matchedMaterialIds = await FindMaterialIdsAsync(filter);
            query = query.Where(order =>
                order.OrderNo.ToLower().Contains(filter) ||
                matchedMaterialIds.Contains(order.ProductMaterialId));
        }

        if (input.Status.HasValue)
        {
            query = query.Where(order => order.Status == input.Status.Value);
        }

        if (input.LineId.HasValue)
        {
            query = query.Where(order => order.AssignedLineId == input.LineId.Value);
        }

        if (input.PlannedStartDateFrom.HasValue)
        {
            var from = input.PlannedStartDateFrom.Value.Date;
            query = query.Where(order => order.PlannedStartDate >= from);
        }

        if (input.PlannedStartDateTo.HasValue)
        {
            var to = input.PlannedStartDateTo.Value.Date.AddDays(1);
            query = query.Where(order => order.PlannedStartDate < to);
        }

        var totalCount = await _workOrderRepository.AsyncExecuter.CountAsync(query);

        var rows = await _workOrderRepository.AsyncExecuter.ToListAsync(
            ApplySorting(query, input.Sorting).Skip(skipCount).Take(maxResultCount));

        var items = await MapOrdersAsync(rows, includeDetails: false);
        return new PagedResultDto<WorkOrderDto>(totalCount, items);
    }

    /// <summary>工单详情，含领料明细与报工记录。</summary>
    public virtual async Task<WorkOrderDto> GetAsync(Guid id)
    {
        var order = await GetOrderAsync(id, includeDetails: true);
        var items = await MapOrdersAsync(new[] { order }, includeDetails: true);
        return items[0];
    }

    /// <summary>工单领料明细（创建时按生效 BOM 版本展开的结果 + 已领数量）。</summary>
    public virtual async Task<List<WorkOrderMaterialDto>> GetMaterialsAsync(Guid id)
    {
        var order = await GetOrderAsync(id, includeDetails: true);
        var materials = await _materialRepository.LoadMaterialsAsync(order.Materials.Select(line => line.MaterialId));
        return order.Materials
            .Select(line => MapMaterial(line, materials))
            .ToList();
    }

    /// <summary>
    /// 创建工单。按 D-M3-3 在创建时锁定当前生效 BOM 版本（<c>bom_header_id</c>）并展开领料明细；
    /// 工单号缺省由单据编号规则生成（<c>WO</c> + yyyyMMdd + 5 位流水）。
    /// </summary>
    [Authorize(MesPermissions.WorkOrders.Manage)]
    public virtual async Task<WorkOrderDto> CreateAsync(CreateWorkOrderDto input)
    {
        var order = await _workOrderManager.CreateAsync(
            input.ProductMaterialId,
            input.PlannedQty,
            input.PlannedStartDate,
            input.PlannedEndDate,
            routeId: input.RouteId,
            orderNo: input.OrderNo);

        // WorkOrderManager.CreateAsync 内部已完成落库（含领料明细），此处不可重复 Insert；
        // 指定产线属应用层补充信息，走 Update 落库。
        if (input.AssignedLineId.HasValue)
        {
            order.AssignLine(input.AssignedLineId);
            order = await _workOrderRepository.UpdateAsync(order, autoSave: true);
        }

        var items = await MapOrdersAsync(new[] { order }, includeDetails: true);
        return items[0];
    }

    /// <summary>
    /// 下达工单：Created → Released。下达前按 D-M3-3 复核创建时锁定的 BOM 版本仍为 Approved，
    /// 否则抛 <c>Mes:WorkOrder:BomVersionObsolete</c>。
    /// </summary>
    [Authorize(MesPermissions.WorkOrders.Manage)]
    public virtual async Task<WorkOrderDto> ReleaseAsync(Guid id)
    {
        var order = await GetOrderAsync(id, includeDetails: true);
        order = await _workOrderManager.ReleaseAsync(order);
        return await MapSingleAsync(order);
    }

    /// <summary>取消工单：Created / Released → Cancelled（终态）。已完工工单请走冲销流程。</summary>
    [Authorize(MesPermissions.WorkOrders.Manage)]
    public virtual async Task<WorkOrderDto> CancelAsync(Guid id)
    {
        var order = await GetOrderAsync(id, includeDetails: true);
        order = await _workOrderManager.CancelAsync(order);
        return await MapSingleAsync(order);
    }

    /// <summary>关闭工单：Completed → Closed（终态归档）。</summary>
    [Authorize(MesPermissions.WorkOrders.Manage)]
    public virtual async Task<WorkOrderDto> CloseAsync(Guid id)
    {
        var order = await GetOrderAsync(id, includeDetails: true);
        order = await _workOrderManager.CloseAsync(order);
        return await MapSingleAsync(order);
    }

    /// <summary>
    /// 领料确认：按明细行累加已领数量，仅 <c>Released</c> / <c>InProgress</c> 可领料，
    /// 数量口径由聚合根 <c>IssueMaterial</c> 校验（必须大于 0 且不得超过剩余应领数量）。
    /// 领料不触发状态流转（Released → InProgress 由首次报工触发）；库存账务按 D-M3-4 归 M4。
    /// </summary>
    [Authorize(MesPermissions.Production.Execute)]
    public virtual async Task<WorkOrderDto> IssueAsync(Guid id, IssueWorkOrderDto input)
    {
        if (input.Items == null || input.Items.Count == 0)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.IssueItemsRequired);
        }

        var order = await GetOrderAsync(id, includeDetails: true);

        if (order.Status != WorkOrderStatus.Released && order.Status != WorkOrderStatus.InProgress)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.InvalidStateTransition)
                .WithData("currentStatus", order.Status.ToString())
                .WithData("targetStatus", WorkOrderStatus.InProgress.ToString());
        }

        // 先完成聚合根数量校验（超出待领数量等），再按 D-M4-16 口径 C 解析来源仓并扣库存；
        // 两者同一 UoW，库存不足时工单侧数量累加一并回滚（D-M4-7）。
        // 落地顺序固定为「聚合根校验 → 扣库存 → 写回工单」：生产环境由 UoW 事务保证原子，
        // 同时避免 SQLite 集成测试禁用 UoW 事务时留下「已累加领料但未扣库存」的中间态。
        var deductions = new List<(Guid MaterialId, decimal Qty, Guid? WarehouseId)>();

        foreach (var item in input.Items)
        {
            var line = order.FindMaterialByMaterial(item.MaterialId)
                       ?? throw new BusinessException(MesDomainErrorCodes.WorkOrder.MaterialLineNotFound)
                           .WithData("materialId", item.MaterialId);

            order.IssueMaterial(line.Id, item.IssuedQty);
            deductions.Add((item.MaterialId, item.IssuedQty, item.WarehouseId));
        }

        foreach (var deduction in deductions)
        {
            var warehouseId = await ResolveIssueWarehouseAsync(deduction.MaterialId, deduction.WarehouseId);
            await _inventoryManager.DeductAsync(new DeductInventoryInput(
                deduction.MaterialId,
                warehouseId,
                deduction.Qty,
                order.OrderNo,
                OutboundTargetType.Production));
        }

        // 领料只累加数量，不触发状态流转：Released → InProgress 由首次报工触发（需求文档 §11.2 / M3-S0 状态表）。
        await _workOrderRepository.UpdateAsync(order, autoSave: true);

        return await MapSingleAsync(order);
    }

    /// <summary>
    /// 报工：按工序或按工单整体归集工时与产量，累计写回 <c>ActualHours</c> / <c>ActualOutput</c>；
    /// 首次报工成功后工单自动由 Released 进入 InProgress（状态机承接，非法状态抛 InvalidStateTransition）。
    /// 进度按 <c>ActualOutput / PlannedQty</c> 回写计算，不落库冗余列。
    /// </summary>
    [Authorize(MesPermissions.WorkOrders.Manage)]
    public virtual async Task<WorkOrderDto> ReportAsync(Guid id, ReportWorkOrderDto input)
    {
        var order = await GetOrderAsync(id, includeDetails: true);

        if (order.Status != WorkOrderStatus.Released && order.Status != WorkOrderStatus.InProgress)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.InvalidStateTransition)
                .WithData("currentStatus", order.Status.ToString())
                .WithData("targetStatus", WorkOrderStatus.InProgress.ToString());
        }

        if (input.StepId.HasValue)
        {
            await EnsureStepBelongsToRouteAsync(order, input.StepId.Value);
        }

        order.AddReport(
            GuidGenerator.Create(),
            input.StepId,
            input.ActualHours,
            input.QualifiedQty,
            input.DefectiveQty,
            input.ScrapQty,
            input.ReporterId ?? CurrentUser.Id,
            input.ReportTime ?? Clock.Now);

        order = order.Status == WorkOrderStatus.Released
            ? await _workOrderManager.StartAsync(order)
            : await _workOrderRepository.UpdateAsync(order, autoSave: true);

        return await MapSingleAsync(order);
    }

    /// <summary>
    /// 完工入库（D-M4-17 口径 A：入库仓与批次号由入参指定）。
    /// 同一 UoW 内先由 <see cref="WorkOrderManager"/> 完成状态流转与前置校验，
    /// 再按实际产出 <c>ActualOutput</c> 对产品物料执行入库记账（D-M4-7：领域层不反向依赖 M3）。
    /// </summary>
    [Authorize(MesPermissions.Production.Execute)]
    public virtual async Task<WorkOrderDto> CompleteAsync(Guid id, CompleteWorkOrderDto input)
    {
        if (!input.WarehouseId.HasValue || input.WarehouseId.Value == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.Warehouse.NotFound)
                .WithData("warehouseId", Guid.Empty);
        }

        var warehouseId = input.WarehouseId.Value;
        await EnsureWarehouseExistsAsync(warehouseId);

        var order = await GetOrderAsync(id, includeDetails: true);

        // 入库量必须在状态流转前解析：CompleteAsync 会改写 ActualOutput 相关状态，
        // 且多工序场景下 ActualOutput 是各工序合格数的累加（回归 3.4.6）。
        var inboundQty = await ResolveCompletedQtyAsync(order);
        order = await _workOrderManager.CompleteAsync(order);

        if (inboundQty > 0m)
        {
            await _inventoryManager.ReceiveAsync(new ReceiveInventoryInput(
                order.ProductMaterialId,
                warehouseId,
                inboundQty,
                order.OrderNo,
                InboundSourceType.Production,
                input.BatchNo,
                input.UnitCost));
        }

        return await MapSingleAsync(order);
    }

    /// <summary>
    /// 完工入库计量口径（回归 3.4.6 修复）。
    /// <para>
    /// <see cref="WorkOrder.ActualOutput"/> 是各工序报工合格数的<b>累加</b>（见 <see cref="WorkOrder.AddReport"/>），
    /// 多工序场景下直接拿它入库会让入库量按工序道数虚高：2 道工序各报合格 10 件 → 工单 <c>ActualOutput = 20</c>，
    /// 但成品只有 10 件，却按 20 件入库。
    /// </para>
    /// <para>
    /// 口径：工单绑定工艺路线时，成品数取<b>末道工序</b>（<c>SequenceNo</c> 最大）的报工合格数；
    /// 未绑路线、末道工序尚未报工（例如只按工单整体报工）或末道合格数为 0 时，回落 <c>ActualOutput</c>，
    /// 保持 M3 既有「单工序/整体报工」行为不变。
    /// </para>
    /// </summary>
    private async Task<decimal> ResolveCompletedQtyAsync(WorkOrder order)
    {
        if (order.ActualOutput <= 0m)
        {
            return 0m;
        }

        if (!order.RouteId.HasValue)
        {
            return order.ActualOutput;
        }

        var query = await _processRouteRepository.WithDetailsAsync(x => x.Steps);
        var route = await AsyncExecuter.FirstOrDefaultAsync(
            query.Where(x => x.Id == order.RouteId.Value));

        var lastStepId = route?.Steps
            .OrderBy(x => x.SequenceNo)
            .LastOrDefault()?.Id;

        if (!lastStepId.HasValue)
        {
            return order.ActualOutput;
        }

        var finalStepQty = order.Reports
            .Where(x => x.StepId == lastStepId.Value)
            .Sum(x => x.QualifiedQty);

        return finalStepQty > 0m ? finalStepQty : order.ActualOutput;
    }

    /// <summary>
    /// 解析领料来源仓（D-M4-16 口径 C）：入参指定优先，留空时回落物料默认仓；
    /// 两者皆空或物料不存在时抛 <c>Mes:Material:DefaultWarehouseNotFound</c> 语义的仓库缺失错误。
    /// </summary>
    private async Task<Guid> ResolveIssueWarehouseAsync(Guid materialId, Guid? warehouseIdFromInput)
    {
        if (warehouseIdFromInput.HasValue && warehouseIdFromInput.Value != Guid.Empty)
        {
            await EnsureWarehouseExistsAsync(warehouseIdFromInput.Value);
            return warehouseIdFromInput.Value;
        }

        var material = await _materialRepository.FindAsync(materialId);
        if (material == null)
        {
            throw new BusinessException(MesDomainErrorCodes.Material.NotFound).WithData("materialId", materialId);
        }

        if (!material.DefaultWarehouseId.HasValue || material.DefaultWarehouseId.Value == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.Material.DefaultWarehouseNotFound)
                .WithData("materialId", materialId);
        }

        await EnsureWarehouseExistsAsync(material.DefaultWarehouseId.Value);
        return material.DefaultWarehouseId.Value;
    }

    /// <summary>校验仓库存在且可用（未软删除），不存在时抛 <c>Mes:Warehouse:NotFound</c>。</summary>
    private async Task EnsureWarehouseExistsAsync(Guid warehouseId)
    {
        if (warehouseId == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.Warehouse.NotFound).WithData("warehouseId", warehouseId);
        }

        if (await _warehouseRepository.FindAsync(warehouseId) == null)
        {
            throw new BusinessException(MesDomainErrorCodes.Warehouse.NotFound).WithData("warehouseId", warehouseId);
        }
    }

    private async Task<WorkOrder> GetOrderAsync(Guid id, bool includeDetails)
    {
        var order = await _workOrderRepository.FindAsync(id, includeDetails: includeDetails);
        if (order == null)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.NotFound).WithData("id", id);
        }

        return order;
    }

    /// <summary>校验报工工序属于工单绑定的工艺路线，未绑定路线或工序不存在一律按工序不存在处理。</summary>
    private async Task EnsureStepBelongsToRouteAsync(WorkOrder order, Guid stepId)
    {
        if (!order.RouteId.HasValue)
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessStep.NotFound).WithData("stepId", stepId);
        }

        var routes = await _processRouteRepository.LoadRoutesAsync(new[] { order.RouteId });
        if (!routes.TryGetValue(order.RouteId.Value, out var route) || route.FindStep(stepId) == null)
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessStep.NotFound).WithData("stepId", stepId);
        }
    }

    /// <summary>按物料编码 / 名称模糊命中物料 ID，用于列表过滤条件（与工单号过滤同层拼接）。</summary>
    private async Task<List<Guid>> FindMaterialIdsAsync(string filter)
    {
        var query = await _materialRepository.GetQueryableAsync();
        return await _materialRepository.AsyncExecuter.ToListAsync(
            query.Where(material => material.Code.ToLower().Contains(filter) ||
                                    material.Name.ToLower().Contains(filter))
                .Select(material => material.Id));
    }

    /// <summary>
    /// 排序字段白名单：orderNo / status / plannedQty / plannedStartDate / plannedEndDate /
    /// actualHours / actualOutput / creationTime，命中白名单外字段抛 <c>Mes:Querying:InvalidSorting</c>。
    /// </summary>
    private static IQueryable<WorkOrder> ApplySorting(IQueryable<WorkOrder> query, string? sorting)
    {
        IOrderedQueryable<WorkOrder>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "orderno" => query.ApplyOrder(ordered, order => order.OrderNo, descending),
                "status" => query.ApplyOrder(ordered, order => order.Status, descending),
                "plannedqty" => query.ApplyOrder(ordered, order => order.PlannedQty, descending),
                "plannedstartdate" => query.ApplyOrder(ordered, order => order.PlannedStartDate, descending),
                "plannedenddate" => query.ApplyOrder(ordered, order => order.PlannedEndDate, descending),
                "actualhours" => query.ApplyOrder(ordered, order => order.ActualHours, descending),
                "actualoutput" => query.ApplyOrder(ordered, order => order.ActualOutput, descending),
                "creationtime" => query.ApplyOrder(ordered, order => order.CreationTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.ApplyOrder(null, order => order.CreationTime, descending: true);
    }

    private async Task<WorkOrderDto> MapSingleAsync(WorkOrder order)
    {
        var items = await MapOrdersAsync(new[] { order }, includeDetails: true);
        return items[0];
    }

    /// <summary>批量映射工单 DTO：一次批量查库补齐产品物料、BOM 版本号、路线与产线名称。</summary>
    private async Task<List<WorkOrderDto>> MapOrdersAsync(IReadOnlyList<WorkOrder> orders, bool includeDetails)
    {
        if (orders.Count == 0)
        {
            return new List<WorkOrderDto>();
        }

        var materialIds = orders.Select(order => order.ProductMaterialId)
            .Concat(orders.SelectMany(order => order.Materials).Select(line => line.MaterialId))
            .Distinct()
            .ToList();

        var materials = await _materialRepository.LoadMaterialsAsync(materialIds);
        var lines = await _productionLineRepository.LoadProductionLinesAsync(orders.Select(order => order.AssignedLineId));
        var routes = await _processRouteRepository.LoadRoutesAsync(orders.Select(order => order.RouteId));
        var bomHeaders = await _bomHeaderRepository.LoadBomHeadersAsync(orders.Select(order => order.BomHeaderId));

        return orders.Select(order => MapOrder(order, materials, lines, routes, bomHeaders, includeDetails)).ToList();
    }

    private WorkOrderDto MapOrder(
        WorkOrder order,
        IReadOnlyDictionary<Guid, Material> materials,
        IReadOnlyDictionary<Guid, ProductionLine> lines,
        IReadOnlyDictionary<Guid, ProcessRoute> routes,
        IReadOnlyDictionary<Guid, BomHeader> bomHeaders,
        bool includeDetails)
    {
        var dto = _mappers.MapToWorkOrderDto(order);

        dto.CreationTime = order.CreationTime;
        dto.MaterialCount = order.Materials.Count;
        dto.ReportCount = order.Reports.Count;
        dto.ProgressPercent = CalculateProgress(order);

        if (materials.TryGetValue(order.ProductMaterialId, out var product))
        {
            dto.ProductMaterialCode = product.Code;
            dto.ProductMaterialName = product.Name;
        }

        if (bomHeaders.TryGetValue(order.BomHeaderId, out var bomHeader))
        {
            dto.BomVersionNo = bomHeader.VersionNo;
        }

        if (order.AssignedLineId.HasValue && lines.TryGetValue(order.AssignedLineId.Value, out var line))
        {
            dto.AssignedLineName = line.Name;
        }

        routes.TryGetValue(order.RouteId ?? Guid.Empty, out var route);
        dto.RouteName = route?.Name;

        if (!includeDetails)
        {
            dto.Materials = new List<WorkOrderMaterialDto>();
            dto.Reports = new List<WorkOrderReportDto>();
            return dto;
        }

        dto.Materials = order.Materials
            .Select(material => MapMaterial(material, materials))
            .ToList();

        var stepNames = route?.Steps.ToDictionary(step => step.Id, step => step.StepName)
                        ?? new Dictionary<Guid, string>();

        dto.Reports = order.Reports
            .OrderByDescending(report => report.ReportTime)
            .Select(report =>
            {
                var reportDto = _mappers.MapToWorkOrderReportDto(report);
                if (report.StepId.HasValue && stepNames.TryGetValue(report.StepId.Value, out var stepName))
                {
                    reportDto.StepName = stepName;
                }

                return reportDto;
            })
            .ToList();

        return dto;
    }

    private WorkOrderMaterialDto MapMaterial(
        WorkOrderMaterial material,
        IReadOnlyDictionary<Guid, Material> materials)
    {
        var dto = _mappers.MapToWorkOrderMaterialDto(material);

        if (materials.TryGetValue(material.MaterialId, out var item))
        {
            dto.MaterialCode = item.Code;
            dto.MaterialName = item.Name;
            dto.MaterialUnit = item.Unit;
        }

        return dto;
    }

    /// <summary>工单进度百分比：实际产出 / 计划产量，保留 2 位小数；计划产量非正时按 0 处理。</summary>
    private static decimal CalculateProgress(WorkOrder order)
    {
        if (order.PlannedQty <= 0)
        {
            return 0m;
        }

        return Math.Round(order.ActualOutput * 100m / order.PlannedQty, 2, MidpointRounding.AwayFromZero);
    }
}
