using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Timing;

namespace Mes.Boms;

/// <summary>
/// BOM 多级展开领域服务（M2-S2，需求文档 §11.1）。
/// 采用 BFS 队列迭代（非递归），显式持有祖先链做环检测，
/// 因此环形 BOM（A→B→A）抛 <see cref="MesDomainErrorCodes.Bom.CircularReference"/> 而非栈溢出（A4/A5）。
/// 用量口径（D-M2-4）：子件总用量 = Σ(各分支 quantity 连乘) × Π(1 + lossRate)；includeLossRate=false 时不计损耗。
/// 去重口径：同一 BOM 头在一次展开内只读取一次（见 <c>headerCache</c>），
/// 物料级全局去重会漏算跨分支用量（A2），故用量按分支累加、层级取最浅（D-M2-5）。
/// </summary>
public class BomExpansionService : DomainService
{
    private readonly IRepository<BomHeader, Guid> _bomHeaderRepository;
    private readonly IClock _clock;

    public BomExpansionService(IRepository<BomHeader, Guid> bomHeaderRepository, IClock clock)
    {
        _bomHeaderRepository = bomHeaderRepository;
        _clock = clock;
    }

    /// <summary>
    /// 按 BOM 头展开多级用量。按头 id 展开不校验生效状态，允许 Draft 试算（D-M2-6）；
    /// 下钻时子件取各自的生效版本（Approved 且已生效），无生效版本视为叶子。
    /// </summary>
    /// <param name="root">展开起点 BOM 头（需已加载明细）。</param>
    /// <param name="maxLevel">层级上限，默认 10、硬上限 20（D-M2-4）。</param>
    /// <param name="includeLossRate">是否按损耗率折算。</param>
    public virtual async Task<BomExpansionResult> ExpandAsync(
        BomHeader root,
        int? maxLevel = null,
        bool includeLossRate = true)
    {
        Check.NotNull(root, nameof(root));

        var levelLimit = BomManager.NormalizeMaxLevel(maxLevel);
        var aggregated = new Dictionary<Guid, (int Level, decimal Usage, Guid SourceLineId)>();
        var headerCache = new Dictionary<Guid, IReadOnlyList<BomLine>>();
        var maxLevelReached = false;
        var reachedLevel = 0;
        var cacheHits = 0;
        var cacheMisses = 0;

        var queue = new Queue<ExpandNode>();
        var rootAncestors = new List<Guid> { root.ProductMaterialId };

        foreach (var line in root.Lines)
        {
            if (line.ChildMaterialId == root.ProductMaterialId)
            {
                throw new BusinessException(MesDomainErrorCodes.Bom.SelfReference)
                    .WithData("materialId", line.ChildMaterialId);
            }

            queue.Enqueue(new ExpandNode(
                line.ChildMaterialId,
                1,
                ApplyLine(line, 1m, includeLossRate),
                rootAncestors,
                line.Id));
        }

        while (queue.Count > 0)
        {
            var node = queue.Dequeue();

            if (aggregated.TryGetValue(node.MaterialId, out var existing))
            {
                // BFS 保证先入队的层级更浅，来源行取首次计入（最浅分支）那条，供工单明细溯源。
                aggregated[node.MaterialId] = (
                    Math.Min(existing.Level, node.Level),
                    existing.Usage + node.Factor,
                    existing.SourceLineId);
            }
            else
            {
                aggregated[node.MaterialId] = (node.Level, node.Factor, node.SourceLineId);
            }

            reachedLevel = Math.Max(reachedLevel, node.Level);

            var (children, cacheHit) = await GetChildLinesAsync(node.MaterialId, headerCache);
            if (cacheHit)
            {
                cacheHits++;
            }
            else
            {
                cacheMisses++;
            }

            if (children.Count == 0)
            {
                continue;
            }

            if (node.Level >= levelLimit)
            {
                maxLevelReached = true;
                continue;
            }

            // 祖先链含当前节点，用于识别回到路径上已有物料的环。
            var path = new List<Guid>(node.Ancestors) { node.MaterialId };

            foreach (var child in children)
            {
                if (path.Contains(child.ChildMaterialId))
                {
                    var loop = string.Join(" -> ", path.Select(id => id.ToString()));
                    throw new BusinessException(MesDomainErrorCodes.Bom.CircularReference)
                        .WithData("path", $"{loop} -> {child.ChildMaterialId}");
                }

                queue.Enqueue(new ExpandNode(
                    child.ChildMaterialId,
                    node.Level + 1,
                    ApplyLine(child, node.Factor, includeLossRate),
                    path,
                    child.Id));
            }
        }

        var items = aggregated
            .OrderBy(kv => kv.Value.Level)
            .ThenBy(kv => kv.Key)
            .Select(kv => new BomExpansionItem(
                kv.Key,
                kv.Value.Level,
                Math.Round(kv.Value.Usage, 4, MidpointRounding.AwayFromZero),
                kv.Value.SourceLineId))
            .ToList();

        return new BomExpansionResult(
            root.ProductMaterialId,
            root.Id,
            levelLimit,
            items,
            maxLevelReached,
            reachedLevel,
            cacheHits,
            cacheMisses);
    }

    /// <summary>单条明细的用量系数：父系数 × 单位用量 ×（含损耗时）(1 + 损耗率)。</summary>
    private static decimal ApplyLine(BomLine line, decimal parentFactor, bool includeLossRate)
    {
        var factor = parentFactor * line.Quantity;
        return includeLossRate ? factor * (1m + line.LossRate) : factor;
    }

    /// <summary>
    /// 取某物料生效版本 BOM 的明细；无生效版本视为叶子。同一 BOM 头在一次展开内只读取一次。
    /// 返回值的第二个字段标识本次是否命中缓存，供上层统计命中率。
    /// </summary>
    private async Task<(IReadOnlyList<BomLine> Lines, bool CacheHit)> GetChildLinesAsync(
        Guid productMaterialId,
        Dictionary<Guid, IReadOnlyList<BomLine>> headerCache)
    {
        if (headerCache.TryGetValue(productMaterialId, out var cached))
        {
            return (cached, true);
        }

        var today = _clock.Now.Date;
        var candidates = await _bomHeaderRepository.GetListAsync(
            h => h.ProductMaterialId == productMaterialId
                 && h.Status == DocumentStatus.Approved
                 && (h.EffectiveDate == null || h.EffectiveDate <= today),
            includeDetails: true);

        var header = candidates
            .OrderByDescending(h => h.EffectiveDate ?? DateTime.MinValue)
            .ThenByDescending(h => h.VersionNo, StringComparer.Ordinal)
            .FirstOrDefault();

        var lines = header == null
            ? (IReadOnlyList<BomLine>)Array.Empty<BomLine>()
            : header.Lines.ToList();

        headerCache[productMaterialId] = lines;
        return (lines, false);
    }

    /// <summary>BFS 队列节点：物料、层级、累计用量系数、祖先链（自根起）、来源 BOM 明细行。</summary>
    private sealed class ExpandNode
    {
        public ExpandNode(Guid materialId, int level, decimal factor, List<Guid> ancestors, Guid sourceLineId)
        {
            MaterialId = materialId;
            Level = level;
            Factor = factor;
            Ancestors = ancestors;
            SourceLineId = sourceLineId;
        }

        public Guid MaterialId { get; }

        public int Level { get; }

        public decimal Factor { get; }

        public List<Guid> Ancestors { get; }

        /// <summary>取该节点所用的 BOM 明细行 ID，供展开结果回带溯源（M3-S2 工单明细）。</summary>
        public Guid SourceLineId { get; }
    }
}
