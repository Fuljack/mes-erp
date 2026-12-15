using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.Warehouses;

/// <summary>
/// 仓库（数据库设计.md §4.2，对应表 app_warehouses）。
/// 聚合根：支持父子仓库树形层级，存在下级仓库时不可删。
/// </summary>
public class Warehouse : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    /// <summary>租户 ID，NULL 表示宿主数据。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>仓库编码，租户内唯一（uk_warehouses_tenant_code）。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>仓库名称。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>上级仓库，外键指向本表 id。</summary>
    public Guid? ParentId { get; set; }

    /// <summary>所在位置描述。</summary>
    public string? Location { get; set; }

    /// <summary>是否启用。</summary>
    public bool IsActive { get; set; } = true;

    protected Warehouse()
    {
    }

    public Warehouse(Guid id, string code, string name)
        : base(id)
    {
        SetCode(code);
        ChangeName(name);
        IsActive = true;
    }

    /// <summary>设置仓库编码：非空、去首尾空白后不得为空。</summary>
    public virtual void SetCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new BusinessException(MesDomainErrorCodes.Warehouse.CodeRequired);
        }

        Code = code.Trim();
    }

    /// <summary>修改仓库名称，不允许为空。</summary>
    public virtual void ChangeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessException(MesDomainErrorCodes.Warehouse.NameRequired);
        }

        Name = name.Trim();
    }

    /// <summary>修改所在位置描述，空白视为未填写。</summary>
    public virtual void SetLocation(string? location)
    {
        Location = string.IsNullOrWhiteSpace(location) ? null : location.Trim();
    }

    /// <summary>
    /// 设置上级仓库。仅做聚合内自引用校验；
    /// 上级存在性与层级循环校验由 WarehouseManager 负责。
    /// </summary>
    public virtual void SetParent(Guid? parentId)
    {
        if (parentId == Guid.Empty)
        {
            parentId = null;
        }

        if (parentId.HasValue && parentId.Value == Id)
        {
            throw new BusinessException(MesDomainErrorCodes.Warehouse.ParentSelfReference);
        }

        ParentId = parentId;
    }

    /// <summary>启用仓库。</summary>
    public virtual void Activate()
    {
        IsActive = true;
    }

    /// <summary>停用仓库，停用后不可被物料选为默认仓库。</summary>
    public virtual void Deactivate()
    {
        IsActive = false;
    }
}
