namespace Mes.Inventories;

/// <summary>
/// 库存变动类型（数据库设计.md §3.3，对应 app_stock_transactions.transaction_type）。
/// 列类型 varchar(16)，存枚举名称。
/// qty 符号规则由表级 CHECK chk_stock_tx_qty_sign 固化（D-M4-9）：
/// Inbound &gt; 0、Outbound &lt; 0、Adjustment / Reversal ≠ 0。
/// </summary>
public enum TransactionType
{
    /// <summary>入库，qty 为正，伴随 app_inbound_records。</summary>
    Inbound = 0,

    /// <summary>出库，qty 为负，伴随 app_outbound_records。</summary>
    Outbound = 1,

    /// <summary>盘点调整，qty 正负均可但不得为 0，方向由 countedQty - onHandQty 决定。</summary>
    Adjustment = 2,

    /// <summary>红字反向，qty 与被冲销流水方向相反，必须填写 original_transaction_id。</summary>
    Reversal = 3
}
