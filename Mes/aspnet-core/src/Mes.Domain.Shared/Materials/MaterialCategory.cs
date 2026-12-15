namespace Mes.Materials;

/// <summary>
/// 物料类别（数据库设计.md §3.4）。
/// 仅 app_materials.category 使用该枚举，列类型 varchar(32)，存枚举名称。
/// </summary>
public enum MaterialCategory
{
    /// <summary>原材料。</summary>
    RawMaterial = 0,

    /// <summary>半成品。</summary>
    SemiFinished = 1,

    /// <summary>成品。</summary>
    FinishedGood = 2
}
