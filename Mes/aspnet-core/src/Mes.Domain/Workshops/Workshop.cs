using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.Workshops;

/// <summary>
/// 车间（数据库设计.md §4.4，对应表 app_workshops）。
/// 聚合根：车间名称租户内唯一。
/// </summary>
public class Workshop : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    /// <summary>租户 ID，NULL 表示宿主数据。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>车间名称，租户内唯一（uk_workshops_tenant_name）。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>车间位置。</summary>
    public string? Location { get; set; }

    protected Workshop()
    {
    }

    public Workshop(Guid id, string name)
        : base(id)
    {
        ChangeName(name);
    }

    /// <summary>修改车间名称，不允许为空。</summary>
    public virtual void ChangeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessException(MesDomainErrorCodes.Workshop.NameRequired);
        }

        Name = name.Trim();
    }

    /// <summary>修改车间位置描述，空白视为未填写。</summary>
    public virtual void SetLocation(string? location)
    {
        Location = string.IsNullOrWhiteSpace(location) ? null : location.Trim();
    }
}
