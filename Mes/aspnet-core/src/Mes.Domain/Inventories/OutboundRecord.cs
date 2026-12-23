using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.Inventories;

/// <summary>
/// 出库记录（数据库设计.md §4.16，对应表 app_outbound_records）。
/// qty 恒为正，方向由本表语义表达，由 CHECK chk_outbound_qty_positive 保证。
/// </summary>
public class OutboundRecord : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    /// <summary>去向单据号最大长度。</summary>
    public const int TargetDocNoMaxLength = 32;

    /// <summary>租户 ID，NULL 为宿主。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>出库去向，varchar(16) 存枚举名称。</summary>
    public OutboundTargetType TargetType { get; private set; }

    /// <summary>去向单据号（工单号等）。</summary>
    public string TargetDocNo { get; private set; } = string.Empty;

    /// <summary>出库物料，外键指向 app_materials.id（RESTRICT）。</summary>
    public Guid MaterialId { get; private set; }

    /// <summary>出库仓库，外键指向 app_warehouses.id（RESTRICT）。</summary>
    public Guid WarehouseId { get; private set; }

    /// <summary>出库数量，numeric(18,4)，恒为正。</summary>
    public decimal Qty { get; private set; }

    protected OutboundRecord()
    {
    }

    public OutboundRecord(
        Guid id,
        OutboundTargetType targetType,
        string targetDocNo,
        Guid materialId,
        Guid warehouseId,
        decimal qty)
        : base(id)
    {
        TargetType = targetType;
        TargetDocNo = targetDocNo;
        MaterialId = materialId;
        WarehouseId = warehouseId;
        Qty = qty;
    }
}
