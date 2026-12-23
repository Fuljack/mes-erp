using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.Inventories;

/// <summary>
/// 库位（数据库设计.md §4.3，对应表 app_warehouse_locations）。
/// D-M4-2 裁定：本表仅作仓库下的主数据（拣货位与展示层级），台账与流水不补 location_id，
/// 库存粒度维持「物料 × 仓库」；因此本聚合只提供只读查询接口（M4-S5）。
/// 同一仓库内库位编码唯一，由 uk_locations_tenant_warehouse_code 保证。
/// </summary>
public class WarehouseLocation : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    /// <summary>库位编码最大长度。</summary>
    public const int CodeMaxLength = 32;

    /// <summary>库位名称最大长度。</summary>
    public const int NameMaxLength = 64;

    /// <summary>租户 ID，NULL 为宿主。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>所属仓库，外键指向 app_warehouses.id（RESTRICT，库位随仓库存在）。</summary>
    public Guid WarehouseId { get; private set; }

    /// <summary>库位编码，同一仓库内唯一。</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>库位名称，可空。</summary>
    public string? Name { get; private set; }

    /// <summary>是否启用，默认 true。</summary>
    public bool IsActive { get; private set; } = true;

    protected WarehouseLocation()
    {
    }

    public WarehouseLocation(Guid id, Guid warehouseId, string code, string? name = null)
        : base(id)
    {
        WarehouseId = warehouseId;
        Code = code;
        Name = name;
        IsActive = true;
    }
}
