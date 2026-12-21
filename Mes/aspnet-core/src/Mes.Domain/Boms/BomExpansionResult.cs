using System;
using System.Collections.Generic;

namespace Mes.Boms;

/// <summary>
/// BOM 多级展开结果（需求文档 §11.1、API规范.md §8.2 `expand`）。
/// 明细按物料聚合：同一子件跨分支出现时用量求和（A2），层级取最浅（D-M2-5）。
/// </summary>
public class BomExpansionResult
{
    public BomExpansionResult(
        Guid rootMaterialId,
        Guid rootHeaderId,
        int maxLevel,
        IReadOnlyList<BomExpansionItem> items,
        bool maxLevelReached,
        int reachedLevel,
        int headerCacheHits = 0,
        int headerCacheMisses = 0)
    {
        RootMaterialId = rootMaterialId;
        RootHeaderId = rootHeaderId;
        MaxLevel = maxLevel;
        Items = items;
        MaxLevelReached = maxLevelReached;
        ReachedLevel = reachedLevel;
        HeaderCacheHits = headerCacheHits;
        HeaderCacheMisses = headerCacheMisses;
    }

    /// <summary>展开起点（父件/产品）物料。</summary>
    public Guid RootMaterialId { get; }

    /// <summary>展开所用的 BOM 头（版本）。</summary>
    public Guid RootHeaderId { get; }

    /// <summary>本次展开的层级上限。</summary>
    public int MaxLevel { get; }

    /// <summary>按物料聚合后的用量清单（按层级、物料 ID 稳定排序）。</summary>
    public IReadOnlyList<BomExpansionItem> Items { get; }

    /// <summary>是否因达到层级上限而截断（A6）；截断不抛异常。</summary>
    public bool MaxLevelReached { get; }

    /// <summary>实际展开到的最深层级。</summary>
    public int ReachedLevel { get; }

    /// <summary>
    /// BOM 头级缓存命中次数：同一物料的生效 BOM 在本轮展开内被重复引用时不再查库，直接命中缓存。
    /// 与 <see cref="HeaderCacheMisses"/> 一同返回，供应用层输出日志/度量，使缓存命中率可观测。
    /// </summary>
    public int HeaderCacheHits { get; }

    /// <summary>BOM 头级缓存未命中次数（实际查库次数）。</summary>
    public int HeaderCacheMisses { get; }

}

/// <summary>展开结果中的单条物料用量（用量已按 4 位小数取整，与 numeric(18,4) 对齐）。</summary>
public class BomExpansionItem
{
    public BomExpansionItem(Guid materialId, int level, decimal totalUsage, Guid sourceBomLineId = default)
    {
        MaterialId = materialId;
        Level = level;
        TotalUsage = totalUsage;
        SourceBomLineId = sourceBomLineId;
    }

    /// <summary>子件物料 ID。</summary>
    public Guid MaterialId { get; }

    /// <summary>该物料在展开树中的最小层级，1 为直接子件（D-M2-5）。</summary>
    public int Level { get; }

    /// <summary>汇总用量：Σ(各分支 quantity 连乘) × Π(1 + lossRate)（D-M2-4）。</summary>
    public decimal TotalUsage { get; }

    /// <summary>
    /// 该物料首次计入（最浅层级分支）所对应的 BOM 明细行 ID（M3-S2）。
    /// 工单领料明细的 bom_line_id 非空且需可溯源，故展开结果必须回带来源行；
    /// 用手工构造的 <see cref="BomExpansionItem"/> 可能为 <see cref="Guid.Empty"/>。
    /// </summary>
    public Guid SourceBomLineId { get; }
}
