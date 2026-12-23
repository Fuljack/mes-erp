namespace Mes.Inventories;

/// <summary>
/// 出库去向类型（数据库设计.md §3.4，对应 app_outbound_records.target_type）。
/// 列类型 varchar(16)，存枚举名称。
/// D-M4-5 裁定：<see cref="Adjustment"/> 标 deprecated，仅兼容历史数据，新数据一律写 <see cref="StocktakeLoss"/>；
/// 生产退料 ProductionReturn 本期不启用（不定义该值，避免产生非法枚举）。
/// </summary>
public enum OutboundTargetType
{
    /// <summary>工单领料出库。</summary>
    Production = 0,

    /// <summary>盘亏出库（盘点调整差为负）。</summary>
    StocktakeLoss = 1,

    /// <summary>期初建账。</summary>
    Opening = 2,

    /// <summary>历史兼容值，已废弃：新数据不得写入，盘亏统一写 StocktakeLoss。</summary>
    Adjustment = 3
}
