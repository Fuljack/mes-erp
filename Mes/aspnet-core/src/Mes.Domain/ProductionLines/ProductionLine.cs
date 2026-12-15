using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.ProductionLines;

/// <summary>
/// 产线（数据库设计.md §4.5，对应表 app_production_lines）。
/// 聚合根：产线名称在所属车间内唯一，所属车间不可删（RESTRICT）。
/// </summary>
public class ProductionLine : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    /// <summary>租户 ID，NULL 表示宿主数据。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>产线名称（uk_lines_tenant_workshop_name）。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>所属车间，外键指向 app_workshops.id。</summary>
    public Guid WorkshopId { get; set; }

    protected ProductionLine()
    {
    }

    public ProductionLine(Guid id, string name, Guid workshopId)
        : base(id)
    {
        ChangeName(name);
        SetWorkshop(workshopId);
    }

    /// <summary>修改产线名称，不允许为空（车间内唯一由 ProductionLineManager 校验）。</summary>
    public virtual void ChangeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessException(MesDomainErrorCodes.ProductionLine.NameRequired);
        }

        Name = name.Trim();
    }

    /// <summary>
    /// 变更所属车间。仅校验车间 ID 非空；
    /// 车间是否真实存在由 ProductionLineManager 校验（M1-S2 车间-产线层级校验）。
    /// </summary>
    public virtual void SetWorkshop(Guid workshopId)
    {
        if (workshopId == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.ProductionLine.WorkshopRequired);
        }

        WorkshopId = workshopId;
    }
}
