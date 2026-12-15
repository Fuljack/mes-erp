using System;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Entities;
using Volo.Abp.MultiTenancy;

namespace Mes.ProcessRoutes;

/// <summary>
/// 工序（数据库设计.md §4.7，对应表 app_process_steps）。
/// 非聚合根：为 ProcessRoute 聚合内子实体，生命周期从属于所属路线，
/// 不提供独立仓储，也不单独暴露 AppService 与 API。
/// </summary>
public class ProcessStep : Entity<Guid>, IMultiTenant, IFullAuditedObject
{
    /// <summary>租户 ID，NULL 表示宿主数据。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>所属路线，外键指向 app_process_routes.id（级联删除）。</summary>
    public Guid RouteId { get; set; }

    /// <summary>工序序号，路线内唯一且升序（uk_steps_route_seq）。</summary>
    public int SequenceNo { get; set; }

    /// <summary>工序名称（下料/焊接/喷涂/装配/检验）。</summary>
    public string StepName { get; set; } = string.Empty;

    /// <summary>标准工时（小时），精度 numeric(10,2)。</summary>
    public decimal? StandardHours { get; set; }

    public DateTime CreationTime { get; set; }

    public Guid? CreatorId { get; set; }

    public DateTime? LastModificationTime { get; set; }

    public Guid? LastModifierId { get; set; }

    public bool IsDeleted { get; set; }

    public Guid? DeleterId { get; set; }

    public DateTime? DeletionTime { get; set; }

    protected ProcessStep()
    {
    }

    public ProcessStep(Guid id, Guid routeId, int sequenceNo, string stepName)
        : base(id)
    {
        RouteId = routeId;
        SequenceNo = sequenceNo;
        StepName = stepName;
    }
}
