using System;
using System.Collections.Generic;

namespace Mes.Boms;

/// <summary>
/// BOM 多级展开请求体（API规范.md §8.2：POST /bom-headers/{id}/expand）。
/// </summary>
public class ExpandBomHeaderInput
{
    /// <summary>展开层级上限，缺省 10、硬上限 20（D-M2-4）。</summary>
    public int? MaxLevel { get; set; }

    /// <summary>是否按损耗率折算，缺省 true（D-M2-4）。</summary>
    public bool IncludeLossRate { get; set; } = true;
}

/// <summary>
/// BOM 多级展开结果（API规范.md §8.2 响应 data）。
/// </summary>
public class BomExpansionDto
{
    /// <summary>展开所用的 BOM 头。</summary>
    public Guid RootHeaderId { get; set; }

    /// <summary>展开起点（父件/产品）物料。</summary>
    public Guid RootMaterialId { get; set; }

    /// <summary>展开起点（父件/产品）物料编码。</summary>
    public string? RootMaterialCode { get; set; }

    /// <summary>展开起点（父件/产品）物料名称。</summary>
    public string? RootMaterialName { get; set; }

    /// <summary>本次展开的层级上限。</summary>
    public int MaxLevel { get; set; }

    /// <summary>是否因达到层级上限而被截断（D-M2-7）。</summary>
    public bool MaxLevelReached { get; set; }

    /// <summary>实际展开到的最深层级（D-M2-7）。</summary>
    public int ReachedLevel { get; set; }

    /// <summary>BOM 头级缓存命中次数，供日志/度量观测。</summary>
    public int HeaderCacheHits { get; set; }

    /// <summary>BOM 头级缓存未命中次数（实际查库次数）。</summary>
    public int HeaderCacheMisses { get; set; }

    /// <summary>按物料聚合后的用量清单。</summary>
    public List<BomExpansionItemDto> Items { get; set; } = new();
}

/// <summary>
/// 展开结果中的单条物料用量（API规范.md §8.2 items 元素）。
/// </summary>
public class BomExpansionItemDto
{
    /// <summary>子件物料 ID。</summary>
    public Guid MaterialId { get; set; }

    /// <summary>子件物料编码。</summary>
    public string? MaterialCode { get; set; }

    /// <summary>子件物料名称。</summary>
    public string? MaterialName { get; set; }

    /// <summary>子件计量单位。</summary>
    public string? Unit { get; set; }

    /// <summary>该物料在展开树中的最小层级，1 为直接子件（D-M2-5）。</summary>
    public int Level { get; set; }

    /// <summary>汇总用量，保留 4 位小数（D-M2-4）。</summary>
    public decimal TotalUsage { get; set; }
}
