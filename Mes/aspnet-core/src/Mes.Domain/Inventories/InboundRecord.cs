using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.Inventories;

/// <summary>
/// 入库记录（数据库设计.md §4.15，对应表 app_inbound_records）。
/// qty 恒为正，方向由本表语义表达，由 CHECK chk_inbound_qty_positive 保证。
/// 完工入库时与 app_stock_transactions / app_inventory_ledgers 在同一 UoW 内写入（需求文档 §6.3）。
/// </summary>
public class InboundRecord : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    /// <summary>来源单据号最大长度。</summary>
    public const int SourceDocNoMaxLength = 32;

    /// <summary>批次号最大长度。</summary>
    public const int BatchNoMaxLength = 32;

    /// <summary>租户 ID，NULL 为宿主。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>入库来源，varchar(16) 存枚举名称。</summary>
    public InboundSourceType SourceType { get; private set; }

    /// <summary>来源单据号（工单号等）。</summary>
    public string SourceDocNo { get; private set; } = string.Empty;

    /// <summary>入库物料（成品），外键指向 app_materials.id（RESTRICT）。</summary>
    public Guid MaterialId { get; private set; }

    /// <summary>入库仓库，外键指向 app_warehouses.id（RESTRICT）。</summary>
    public Guid WarehouseId { get; private set; }

    /// <summary>入库数量（实际合格产量），numeric(18,4)，恒为正。</summary>
    public decimal Qty { get; private set; }

    /// <summary>批次号，可空，为空表示不分批。</summary>
    public string? BatchNo { get; private set; }

    protected InboundRecord()
    {
    }

    public InboundRecord(
        Guid id,
        InboundSourceType sourceType,
        string sourceDocNo,
        Guid materialId,
        Guid warehouseId,
        decimal qty,
        string? batchNo = null)
        : base(id)
    {
        SourceType = sourceType;
        SourceDocNo = sourceDocNo;
        MaterialId = materialId;
        WarehouseId = warehouseId;
        Qty = qty;
        BatchNo = batchNo;
    }
}
