using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.WorkOrders;

/// <summary>
/// 生产工单（数据库设计.md §4.10，对应表 app_work_orders）。聚合根。
/// 创建时按 D-M3-3 写入生效 BOM 版本 bom_header_id 并展开领料明细；
/// 领料明细 WorkOrderMaterial 与报工记录 WorkOrderReport 均为聚合内子实体，
/// 只能经本聚合根访问与修改。
/// 状态流转规则由 M3-S2 的 WorkOrderStateMachine 承载，本类只提供 SetStatus 原语与数量校验。
/// </summary>
public class WorkOrder : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    /// <summary>工单号长度上限，与 varchar(32) 对齐。</summary>
    public const int OrderNoMaxLength = 32;

    private readonly List<WorkOrderMaterial> _materials = new();
    private readonly List<WorkOrderReport> _reports = new();

    /// <summary>租户 ID，NULL 表示宿主数据。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>工单号，如 WO202612210001，租户内唯一。</summary>
    public string OrderNo { get; private set; } = string.Empty;

    /// <summary>产品物料，外键指向 app_materials.id（RESTRICT）。</summary>
    public Guid ProductMaterialId { get; private set; }

    /// <summary>创建时锁定的 BOM 版本（app_bom_headers.id，RESTRICT），D-M3-3。</summary>
    public Guid BomHeaderId { get; private set; }

    /// <summary>工艺路线（app_process_routes.id，可空；工序级报工按 route 下的 step 记录）。</summary>
    public Guid? RouteId { get; private set; }

    /// <summary>计划产量，numeric(18,4)。</summary>
    public decimal PlannedQty { get; private set; }

    /// <summary>计划开始日期。</summary>
    public DateTime PlannedStartDate { get; private set; }

    /// <summary>计划结束日期，不得早于计划开始日期。</summary>
    public DateTime PlannedEndDate { get; private set; }

    /// <summary>工单状态，默认 Created。</summary>
    public WorkOrderStatus Status { get; private set; } = WorkOrderStatus.Created;

    /// <summary>指派产线（app_production_lines.id，可空，RESTRICT）。</summary>
    public Guid? AssignedLineId { get; private set; }

    /// <summary>累计实际工时，numeric(18,4)。</summary>
    public decimal ActualHours { get; private set; }

    /// <summary>累计实际产出，仅累加合格数（D-M3-6）。</summary>
    public decimal ActualOutput { get; private set; }

    /// <summary>聚合内领料明细集合。</summary>
    public ICollection<WorkOrderMaterial> Materials => _materials;

    /// <summary>聚合内报工记录集合。</summary>
    public ICollection<WorkOrderReport> Reports => _reports;

    protected WorkOrder()
    {
    }

    public WorkOrder(
        Guid id,
        string orderNo,
        Guid productMaterialId,
        Guid bomHeaderId,
        decimal plannedQty,
        DateTime plannedStartDate,
        DateTime plannedEndDate)
        : base(id)
    {
        ChangeOrderNo(orderNo);
        SetProduct(productMaterialId, bomHeaderId);
        SetPlannedQty(plannedQty);
        SetPlannedRange(plannedStartDate, plannedEndDate);
        Status = WorkOrderStatus.Created;
    }

    /// <summary>
    /// 设置工单号，不允许为空且不超过 32 字符。
    /// 编号一经生成即永久不可变（A3 / T-DOC-04）：重复设置同一值幂等通过，改为不同值抛
    /// <see cref="MesDomainErrorCodes.WorkOrder.OrderNoImmutable"/>。
    /// </summary>
    public virtual void ChangeOrderNo(string orderNo)
    {
        if (string.IsNullOrWhiteSpace(orderNo))
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.OrderNoRequired);
        }

        var trimmed = orderNo.Trim();
        if (trimmed.Length > OrderNoMaxLength)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.OrderNoTooLong)
                .WithData("maxLength", OrderNoMaxLength)
                .WithData("actualLength", trimmed.Length);
        }

        if (!string.IsNullOrEmpty(OrderNo) && !string.Equals(OrderNo, trimmed, StringComparison.Ordinal))
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.OrderNoImmutable)
                .WithData("orderNo", OrderNo)
                .WithData("targetOrderNo", trimmed);
        }

        OrderNo = trimmed;
    }

    /// <summary>绑定产品物料与锁定的 BOM 版本；物料/版本是否存在由 WorkOrderManager 校验。</summary>
    public virtual void SetProduct(Guid productMaterialId, Guid bomHeaderId)
    {
        if (productMaterialId == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.ProductMaterialRequired);
        }

        ProductMaterialId = productMaterialId;
        BomHeaderId = bomHeaderId;
    }

    /// <summary>指定工艺路线，null 表示不绑定路线。</summary>
    public virtual void SetRoute(Guid? routeId)
    {
        RouteId = routeId;
    }

    /// <summary>指派产线，null 表示取消指派。</summary>
    public virtual void AssignLine(Guid? lineId)
    {
        AssignedLineId = lineId;
    }

    /// <summary>修改计划产量，必须大于 0。</summary>
    public virtual void SetPlannedQty(decimal plannedQty)
    {
        if (plannedQty <= 0m)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.InvalidPlannedQty)
                .WithData("value", plannedQty);
        }

        PlannedQty = plannedQty;
    }

    /// <summary>修改计划起止日期，结束日期不得早于开始日期（同日合法）。</summary>
    public virtual void SetPlannedRange(DateTime plannedStartDate, DateTime plannedEndDate)
    {
        var start = plannedStartDate.Date;
        var end = plannedEndDate.Date;

        if (end < start)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.InvalidPlannedDateRange)
                .WithData("plannedStartDate", start)
                .WithData("plannedEndDate", end);
        }

        PlannedStartDate = start;
        PlannedEndDate = end;
    }

    /// <summary>状态迁移原语，流转合法性由 WorkOrderStateMachine（M3-S2）判定后调用。</summary>
    public virtual void SetStatus(WorkOrderStatus target)
    {
        Status = target;
    }

    /// <summary>新增领料明细行（BOM 展开结果写入此处）；同一物料不允许重复行。</summary>
    public virtual WorkOrderMaterial AddMaterial(Guid lineId, Guid bomLineId, Guid materialId, decimal requiredQty)
    {
        if (materialId == Guid.Empty || requiredQty <= 0m)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.InvalidPlannedQty)
                .WithData("value", requiredQty);
        }

        if (_materials.Any(m => m.MaterialId == materialId))
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.MaterialDuplicated)
                .WithData("materialId", materialId);
        }

        var line = new WorkOrderMaterial(lineId, Id, bomLineId, materialId, requiredQty);
        _materials.Add(line);
        return line;
    }

    /// <summary>领料：累加已领数量，不得超过应领数量。</summary>
    public virtual WorkOrderMaterial IssueMaterial(Guid lineId, decimal issueQty)
    {
        var line = FindMaterialOrThrow(lineId);

        if (issueQty <= 0m || issueQty > line.RemainingQty)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.IssueQtyInvalid)
                .WithData("value", issueQty)
                .WithData("remainingQty", line.RemainingQty);
        }

        line.AddIssuedQty(issueQty);
        return line;
    }

    /// <summary>
    /// 新增报工记录：报废数计入不良数子集（D-M3-6），
    /// 实际产出只累加合格数，实际工时累加本次工时。
    /// </summary>
    public virtual WorkOrderReport AddReport(
        Guid reportId,
        Guid? stepId,
        decimal actualHours,
        decimal qualifiedQty,
        decimal defectiveQty,
        decimal scrapQty,
        Guid? reporterId,
        DateTime reportTime)
    {
        if (actualHours < 0m || qualifiedQty < 0m || defectiveQty < 0m || scrapQty < 0m)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.InvalidReportQty)
                .WithData("actualHours", actualHours)
                .WithData("qualifiedQty", qualifiedQty)
                .WithData("defectiveQty", defectiveQty)
                .WithData("scrapQty", scrapQty);
        }

        if (scrapQty > defectiveQty)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.InvalidReportQty)
                .WithData("defectiveQty", defectiveQty)
                .WithData("scrapQty", scrapQty);
        }

        var report = new WorkOrderReport(
            reportId, Id, stepId, actualHours, qualifiedQty, defectiveQty, scrapQty, reporterId, reportTime);

        _reports.Add(report);
        ActualHours += actualHours;
        ActualOutput += qualifiedQty;
        return report;
    }

    /// <summary>按 ID 查找领料明细行，未找到返回 null。</summary>
    public virtual WorkOrderMaterial? FindMaterial(Guid lineId)
    {
        return _materials.FirstOrDefault(m => m.Id == lineId);
    }

    /// <summary>按物料 ID 查找领料明细行，未找到返回 null。</summary>
    public virtual WorkOrderMaterial? FindMaterialByMaterial(Guid materialId)
    {
        return _materials.FirstOrDefault(m => m.MaterialId == materialId);
    }

    /// <summary>是否存在未领满的明细行（下达/完工前置校验用）。</summary>
    public virtual bool HasUnissuedMaterial()
    {
        return _materials.Any(m => m.RemainingQty > 0m);
    }

    /// <summary>已报工的工序 ID 集合（完工前置校验「工序是否全部报工」用）。</summary>
    public virtual IReadOnlyCollection<Guid> ReportedStepIds()
    {
        return _reports.Where(r => r.StepId.HasValue).Select(r => r.StepId!.Value).Distinct().ToList();
    }

    private WorkOrderMaterial FindMaterialOrThrow(Guid lineId)
    {
        var line = _materials.FirstOrDefault(m => m.Id == lineId);
        if (line == null)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.MaterialLineNotFound)
                .WithData("lineId", lineId);
        }

        return line;
    }
}
