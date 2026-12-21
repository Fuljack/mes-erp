using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.WorkOrders;

/// <summary>
/// 工单报工记录（数据库设计.md §4.12，对应表 app_work_order_reports）。
/// 聚合内子实体：只能经 <see cref="WorkOrder"/> 访问与修改。
/// 数量口径（D-M3-6）：scrap_qty 是 defective_qty 的子集（0 ≤ scrap_qty ≤ defective_qty），
/// 实际产出只累加 qualified_qty，报废与不良均不计入产出。
/// </summary>
public class WorkOrderReport : FullAuditedEntity<Guid>, IMultiTenant
{
    /// <summary>租户 ID，与所属工单一致。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>所属工单，外键指向 app_work_orders.id（CASCADE）。</summary>
    public Guid WorkOrderId { get; private set; }

    /// <summary>报工工序（app_process_steps.id，可空：未绑定路线时按整单报工）。</summary>
    public Guid? StepId { get; private set; }

    /// <summary>本次实际工时，numeric(18,4)。</summary>
    public decimal ActualHours { get; private set; }

    /// <summary>合格数量，numeric(18,4)，计入实际产出。</summary>
    public decimal QualifiedQty { get; private set; }

    /// <summary>不良数量（含报废），numeric(18,4)。</summary>
    public decimal DefectiveQty { get; private set; }

    /// <summary>报废数量，为不良数量的子集，numeric(18,4)。</summary>
    public decimal ScrapQty { get; private set; }

    /// <summary>报工时间，默认当前时刻。</summary>
    public DateTime ReportTime { get; private set; }

    /// <summary>报工人（IdentityUser 主键，不建跨模块外键）。</summary>
    public Guid? ReporterId { get; private set; }

    protected WorkOrderReport()
    {
    }

    internal WorkOrderReport(
        Guid id,
        Guid workOrderId,
        Guid? stepId,
        decimal actualHours,
        decimal qualifiedQty,
        decimal defectiveQty,
        decimal scrapQty,
        Guid? reporterId,
        DateTime reportTime)
        : base(id)
    {
        // D-M3-6：报废数是不良数的子集，越界直接拒绝（业务侧另有 WorkOrder.AddReport 汇总校验）
        if (scrapQty > defectiveQty)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.InvalidReportQty)
                .WithData("defectiveQty", defectiveQty)
                .WithData("scrapQty", scrapQty);
        }

        WorkOrderId = workOrderId;
        StepId = stepId;
        ActualHours = actualHours;
        QualifiedQty = qualifiedQty;
        DefectiveQty = defectiveQty;
        ScrapQty = scrapQty;
        ReporterId = reporterId;
        ReportTime = reportTime == default ? DateTime.UtcNow : reportTime;
    }
}
