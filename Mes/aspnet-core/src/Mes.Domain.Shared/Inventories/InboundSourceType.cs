namespace Mes.Inventories;

/// <summary>
/// 入库来源类型（数据库设计.md §3.4，对应 app_inbound_records.source_type）。
/// 列类型 varchar(16)，存枚举名称。
/// D-M4-5 裁定：<see cref="Adjustment"/> 标 deprecated，仅兼容历史数据，新数据一律写 <see cref="StocktakeGain"/>。
/// </summary>
public enum InboundSourceType
{
    /// <summary>工单完工入库（需求文档 §6.3）。</summary>
    Production = 0,

    /// <summary>盘盈入库（盘点调整差为正）。</summary>
    StocktakeGain = 1,

    /// <summary>期初建账。</summary>
    Opening = 2,

    /// <summary>历史兼容值，已废弃：新数据不得写入，盘盈统一写 StocktakeGain。</summary>
    Adjustment = 3
}
