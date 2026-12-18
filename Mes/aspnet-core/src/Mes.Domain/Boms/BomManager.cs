using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Materials;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Timing;

namespace Mes.Boms;

/// <summary>
/// BOM 领域服务（M2-S2）。
/// 承担跨聚合业务规则：父件/子件物料存在性、版本号租户+产品内唯一、同一产品生效版本唯一、
/// 自引用与环形引用预校验、状态流转编排、按产品取生效版本。
/// 聚合内部规则（明细编辑性、用量/损耗率范围、状态机）由 <see cref="BomHeader"/> 自身负责。
/// </summary>
public class BomManager : DomainService
{
    /// <summary>展开层级默认值（D-M2-4）。</summary>
    public const int DefaultMaxLevel = 10;

    /// <summary>展开层级硬上限（D-M2-4）。</summary>
    public const int MaxLevelHardLimit = 20;

    private readonly IRepository<BomHeader, Guid> _bomHeaderRepository;
    private readonly IRepository<Material, Guid> _materialRepository;
    private readonly IClock _clock;

    public BomManager(
        IRepository<BomHeader, Guid> bomHeaderRepository,
        IRepository<Material, Guid> materialRepository,
        IClock clock)
    {
        _bomHeaderRepository = bomHeaderRepository;
        _materialRepository = materialRepository;
        _clock = clock;
    }

    /// <summary>
    /// 新建 BOM 头：父件物料必须存在，版本号在「同租户 + 同产品」内唯一。
    /// 版本号重复的最终兜底是唯一索引 uk_bom_headers_tenant_product_version。
    /// </summary>
    public virtual async Task<BomHeader> CreateAsync(
        Guid productMaterialId,
        string versionNo,
        DateTime? effectiveDate = null)
    {
        await EnsureProductMaterialExistsAsync(productMaterialId);
        await CheckVersionDuplicatedAsync(productMaterialId, versionNo);

        var header = new BomHeader(GuidGenerator.Create(), productMaterialId, versionNo);
        header.SetEffectiveDate(effectiveDate);

        return await _bomHeaderRepository.InsertAsync(header);
    }

    /// <summary>校验父件（产品）物料必填且存在。</summary>
    public virtual async Task EnsureProductMaterialExistsAsync(Guid productMaterialId)
    {
        if (productMaterialId == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.ProductMaterialRequired);
        }

        var exists = await _materialRepository.FindAsync(m => m.Id == productMaterialId) != null;
        if (!exists)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.ProductMaterialNotFound)
                .WithData("productMaterialId", productMaterialId);
        }
    }

    /// <summary>校验子件物料必填且存在。</summary>
    public virtual async Task EnsureChildMaterialExistsAsync(Guid childMaterialId)
    {
        if (childMaterialId == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.ChildMaterialRequired);
        }

        var exists = await _materialRepository.FindAsync(m => m.Id == childMaterialId) != null;
        if (!exists)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.ChildMaterialNotFound)
                .WithData("childMaterialId", childMaterialId);
        }
    }

    /// <summary>
    /// 校验版本号在「同租户 + 同产品」内唯一（M2-S1 验收项 1.1、A9）。
    /// 查询经 ABP 多租户过滤器天然限定当前租户。
    /// </summary>
    /// <param name="productMaterialId">父件（产品）物料。</param>
    /// <param name="versionNo">待校验版本号。</param>
    /// <param name="excludeId">修改场景排除自身。</param>
    public virtual async Task CheckVersionDuplicatedAsync(
        Guid productMaterialId,
        string versionNo,
        Guid? excludeId = null)
    {
        if (string.IsNullOrWhiteSpace(versionNo))
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.VersionRequired);
        }

        var normalizedVersionNo = versionNo.Trim();
        var exists = await _bomHeaderRepository.FindAsync(
            h => h.ProductMaterialId == productMaterialId
                 && h.VersionNo == normalizedVersionNo
                 && (excludeId == null || h.Id != excludeId.Value)) != null;

        if (exists)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.VersionDuplicated)
                .WithData("productMaterialId", productMaterialId)
                .WithData("versionNo", normalizedVersionNo);
        }
    }

    /// <summary>改名版本号：先校验唯一性，再落到聚合（聚合校验长度）。</summary>
    public virtual async Task ChangeVersionAsync(BomHeader header, string versionNo)
    {
        Check.NotNull(header, nameof(header));

        await CheckVersionDuplicatedAsync(header.ProductMaterialId, versionNo, header.Id);
        header.ChangeVersionNo(versionNo);
    }

    /// <summary>
    /// 新增明细：子件必须存在、不得为自身产品、不得形成环形引用，
    /// 然后交由聚合完成用量/损耗率/层级校验并挂接明细。
    /// </summary>
    public virtual async Task<BomLine> AddLineAsync(
        BomHeader header,
        Guid childMaterialId,
        decimal quantity,
        decimal lossRate = 0m,
        int bomLevel = 1)
    {
        Check.NotNull(header, nameof(header));

        await EnsureChildMaterialExistsAsync(childMaterialId);
        await EnsureNoCircularReferenceAsync(header.ProductMaterialId, childMaterialId);

        return header.AddLine(GuidGenerator.Create(), childMaterialId, quantity, lossRate, bomLevel);
    }

    /// <summary>
    /// 环形引用预校验（A4/A5）：沿子件的后代链逐层下探，若回到父件本身即判定成环。
    /// 环路长度为 1（自引用）抛 <see cref="MesDomainErrorCodes.Bom.SelfReference"/>，
    /// 长度 ≥ 2 抛 <see cref="MesDomainErrorCodes.Bom.CircularReference"/>，均附环路路径。
    /// 迭代实现 + 已访问集合，保证脏数据下也不会栈溢出。
    /// </summary>
    public virtual async Task EnsureNoCircularReferenceAsync(Guid productMaterialId, Guid childMaterialId)
    {
        if (childMaterialId == productMaterialId)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.SelfReference)
                .WithData("materialId", childMaterialId);
        }

        var visited = new HashSet<Guid> { productMaterialId };
        var queue = new Queue<(Guid MaterialId, List<Guid> Path)>();
        queue.Enqueue((childMaterialId, new List<Guid> { productMaterialId, childMaterialId }));

        while (queue.Count > 0)
        {
            var (materialId, path) = queue.Dequeue();
            if (!visited.Add(materialId))
            {
                continue;
            }

            var header = await GetActiveHeaderAsync(materialId);
            if (header == null)
            {
                continue;
            }

            foreach (var line in header.Lines)
            {
                if (line.ChildMaterialId == productMaterialId)
                {
                    var loop = new List<Guid>(path) { productMaterialId };
                    throw new BusinessException(MesDomainErrorCodes.Bom.CircularReference)
                        .WithData("path", string.Join(" -> ", loop));
                }

                if (!visited.Contains(line.ChildMaterialId))
                {
                    var nextPath = new List<Guid>(path) { line.ChildMaterialId };
                    queue.Enqueue((line.ChildMaterialId, nextPath));
                }
            }
        }
    }

    /// <summary>
    /// 同一产品仅允许一条 Approved（D-M2-3）：审批通过前做应用层二次校验，
    /// 最终兜底是部分唯一索引 uk_bom_headers_product_approved。
    /// </summary>
    public virtual async Task EnsureNoApprovedConflictAsync(Guid productMaterialId, Guid excludeId)
    {
        var approved = await _bomHeaderRepository.FindAsync(
            h => h.ProductMaterialId == productMaterialId
                 && h.Status == DocumentStatus.Approved
                 && h.Id != excludeId) != null;

        if (approved)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.ApprovedVersionConflict)
                .WithData("productMaterialId", productMaterialId);
        }
    }

    /// <summary>提交审批：Draft → PendingApproval（聚合校验至少一条明细）。</summary>
    public virtual Task SubmitAsync(BomHeader header)
    {
        Check.NotNull(header, nameof(header));

        header.Submit();
        return Task.CompletedTask;
    }

    /// <summary>审批通过：PendingApproval → Approved，先校验同产品无其他生效版本。</summary>
    public virtual async Task ApproveAsync(BomHeader header)
    {
        Check.NotNull(header, nameof(header));

        await EnsureNoApprovedConflictAsync(header.ProductMaterialId, header.Id);
        header.Approve();
    }

    /// <summary>审批驳回：PendingApproval → Draft（D-M2-2）。</summary>
    public virtual Task RejectAsync(BomHeader header)
    {
        Check.NotNull(header, nameof(header));

        header.Reject();
        return Task.CompletedTask;
    }

    /// <summary>作废：非终态 → Voided。</summary>
    public virtual Task CancelAsync(BomHeader header)
    {
        Check.NotNull(header, nameof(header));

        header.Cancel();
        return Task.CompletedTask;
    }

    /// <summary>
    /// 按产品取生效版本（A7 / T-BOM-07）：status = Approved 且 effective_date 为空或已到期，
    /// 多条命中取生效日期最新、版本号最大的一条；无则抛
    /// <see cref="MesDomainErrorCodes.Bom.NoActiveVersion"/>（D-M2-6：仅本入口抛该错误码）。
    /// </summary>
    public virtual async Task<BomHeader> GetActiveVersionAsync(Guid productMaterialId)
    {
        var header = await GetActiveHeaderAsync(productMaterialId);
        if (header == null)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.NoActiveVersion)
                .WithData("productMaterialId", productMaterialId);
        }

        return header;
    }

    /// <summary>
    /// 取某产品的生效 BOM 头，不存在返回 null（供展开算法与引用校验使用，不抛异常）。
    /// </summary>
    public virtual async Task<BomHeader?> GetActiveHeaderAsync(Guid productMaterialId)
    {
        var today = _clock.Now.Date;

        var candidates = await _bomHeaderRepository.GetListAsync(
            h => h.ProductMaterialId == productMaterialId
                 && h.Status == DocumentStatus.Approved
                 && (h.EffectiveDate == null || h.EffectiveDate <= today),
            includeDetails: true);

        return candidates
            .OrderByDescending(h => h.EffectiveDate ?? DateTime.MinValue)
            .ThenByDescending(h => h.VersionNo, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>校验展开层级：默认 10、硬上限 20（D-M2-4），越界抛 <see cref="MesDomainErrorCodes.Bom.MaxLevelInvalid"/>。</summary>
    public static int NormalizeMaxLevel(int? maxLevel)
    {
        var value = maxLevel ?? DefaultMaxLevel;
        if (value < 1 || value > MaxLevelHardLimit)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.MaxLevelInvalid)
                .WithData("value", value)
                .WithData("min", 1)
                .WithData("max", MaxLevelHardLimit);
        }

        return value;
    }
}
