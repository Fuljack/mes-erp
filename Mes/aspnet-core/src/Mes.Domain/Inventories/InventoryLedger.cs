using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.Inventories;

/// <summary>
/// 库存台账（数据库设计.md §4.14，对应表 app_inventory_ledgers）。
/// 粒度固定为「物料 × 仓库」（D-M4-2），一个物料在一个仓库只有一行，由唯一约束
/// uk_ledgers_tenant_material_warehouse 保证。
/// 并发令牌为 PostgreSQL 系统列 xmin，不建列（§1.7 / D-M4-3）。
/// 本阶段（M4-S1）只建结构与约束，扣减、预占等领域行为在 S4 补齐。
/// </summary>
public class InventoryLedger : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    /// <summary>租户 ID，NULL 为宿主。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>物料，外键指向 app_materials.id（RESTRICT）。</summary>
    public Guid MaterialId { get; private set; }

    /// <summary>仓库，外键指向 app_warehouses.id（RESTRICT）。</summary>
    public Guid WarehouseId { get; private set; }

    /// <summary>在库数量，numeric(18,4)，默认 0；不得为负，由 CHECK chk_ledger_onhand_nonneg 兜底。</summary>
    public decimal OnHandQty { get; private set; }

    /// <summary>
    /// 已占用数量，numeric(18,4)，默认 0。
    /// D-M4-11 裁定：本期不启用预占，该列恒为 0，字段保留以对齐前端展示契约。
    /// </summary>
    public decimal ReservedQty { get; private set; }

    /// <summary>最后变动时间，timestamptz，未发生变动时为空。</summary>
    public DateTime? LastUpdatedTime { get; private set; }

    /// <summary>可用量 = 在库数量 - 已占用数量，计算属性不落库（D-M4-11 下数值上等于 OnHandQty）。</summary>
    public decimal AvailableQty => OnHandQty - ReservedQty;

    protected InventoryLedger()
    {
    }

    public InventoryLedger(Guid id, Guid materialId, Guid warehouseId)
        : base(id)
    {
        MaterialId = materialId;
        WarehouseId = warehouseId;
        OnHandQty = 0m;
        ReservedQty = 0m;
    }
}
