using System;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.Inventories;

/// <summary>
/// 库存变动流水（数据库设计.md §4.13，对应表 app_stock_transactions）。
/// 追加型记录，永久保留，不物理删除（删除策略为限制）。
/// qty 带符号存储，符号规则由 CHECK chk_stock_tx_qty_sign 固化（D-M4-9）。
/// 红冲引用 original_transaction_id 由 CHECK chk_stock_tx_reversal_ref 固化为
/// （transaction_type='Reversal'）=（original_transaction_id IS NOT NULL）（D-M4-4）。
/// 本阶段（M4-S1）只建结构与约束，写入与红冲逻辑在 S4 补齐。
/// </summary>
public class StockTransaction : FullAuditedAggregateRoot<Guid>, IHasConcurrencyStamp, IMultiTenant
{
    /// <summary>关联单据号最大长度（工单号 / 调整单号 SA+yyyyMMdd+5 位）。</summary>
    public const int ReferenceDocNoMaxLength = 32;

    /// <summary>调整/红冲原因最大长度（回归 4.9：原因需在流水中可查看）。</summary>
    public const int ReasonMaxLength = 256;

    /// <summary>租户 ID，NULL 为宿主。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>变动类型，varchar(16) 存枚举名称。</summary>
    public TransactionType TransactionType { get; private set; }

    /// <summary>物料，外键指向 app_materials.id（RESTRICT）。</summary>
    public Guid MaterialId { get; private set; }

    /// <summary>仓库，外键指向 app_warehouses.id（RESTRICT）。</summary>
    public Guid WarehouseId { get; private set; }

    /// <summary>带符号数量，numeric(18,4)：入库为正、出库为负，调整与红冲不得为 0。</summary>
    public decimal Qty { get; private set; }

    /// <summary>单位成本，numeric(18,4)，可空（演示环境允许为空）。</summary>
    public decimal? UnitCost { get; private set; }

    /// <summary>关联单据号，可空。</summary>
    public string? ReferenceDocNo { get; private set; }

    /// <summary>被冲销的原流水 ID，仅 Reversal 填写，自引用外键 ON DELETE RESTRICT（D-M4-4）。</summary>
    public Guid? OriginalTransactionId { get; private set; }

    /// <summary>调整原因 / 红冲原因，varchar(256)，可空（回归 4.9、M4-S0 A6：原因可在流水中查看）。</summary>
    public string? Reason { get; private set; }

    /// <summary>业务发生时间，timestamptz，与框架 creation_time 语义不同（可回填补录）。</summary>
    public DateTime CreateTime { get; private set; }

    // 并发令牌 concurrency_stamp（varchar(40)）由 ABP 的 Entity 基类提供并发属性，
    // 本实体实现 IHasConcurrencyStamp 即声明该列归属，不重复声明属性。

    protected StockTransaction()
    {
    }

    public StockTransaction(
        Guid id,
        TransactionType transactionType,
        Guid materialId,
        Guid warehouseId,
        decimal qty,
        DateTime createTime,
        string? referenceDocNo = null,
        decimal? unitCost = null,
        Guid? originalTransactionId = null,
        string? reason = null)
        : base(id)
    {
        TransactionType = transactionType;
        MaterialId = materialId;
        WarehouseId = warehouseId;
        Qty = qty;
        CreateTime = createTime;
        ReferenceDocNo = referenceDocNo;
        UnitCost = unitCost;
        OriginalTransactionId = originalTransactionId;
        Reason = reason;
    }
}
