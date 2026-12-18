using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.Boms;

/// <summary>
/// BOM 头（数据库设计.md §4.8，对应表 app_bom_headers）。
/// 聚合根：绑定产品物料 + 版本号，同一租户、同一产品、同一版本号唯一；
/// 明细 BomLine 为本聚合内子实体，只能经本聚合根访问与修改。
/// 状态流转：Draft → PendingApproval → Approved → Voided，驳回回 Draft（API规范.md §8.2）。
/// </summary>
public class BomHeader : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    /// <summary>版本号长度上限，与 varchar(16) 对齐。</summary>
    public const int VersionNoMaxLength = 16;

    private readonly List<BomLine> _lines = new();

    /// <summary>租户 ID，NULL 表示宿主数据。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>父件（产品）物料，外键指向 app_materials.id（RESTRICT）。</summary>
    public Guid ProductMaterialId { get; private set; }

    /// <summary>版本号，如 V1.0，租户+产品内唯一。</summary>
    public string VersionNo { get; private set; } = string.Empty;

    /// <summary>生效日期；为空表示不限定生效时间。</summary>
    public DateTime? EffectiveDate { get; private set; }

    /// <summary>单据状态，默认 Draft。</summary>
    public DocumentStatus Status { get; private set; } = DocumentStatus.Draft;

    /// <summary>聚合内明细集合。</summary>
    public ICollection<BomLine> Lines => _lines;

    protected BomHeader()
    {
    }

    public BomHeader(Guid id, Guid productMaterialId, string versionNo)
        : base(id)
    {
        SetProductMaterial(productMaterialId);
        ChangeVersionNo(versionNo);
        Status = DocumentStatus.Draft;
    }

    /// <summary>绑定父件（产品）物料，空 Guid 直接拒绝；物料是否存在由 BomManager 校验。</summary>
    public virtual void SetProductMaterial(Guid productMaterialId)
    {
        if (productMaterialId == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.ProductMaterialRequired);
        }

        ProductMaterialId = productMaterialId;
    }

    /// <summary>修改版本号，不允许为空且不超过 16 字符。</summary>
    public virtual void ChangeVersionNo(string versionNo)
    {
        if (string.IsNullOrWhiteSpace(versionNo))
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.VersionRequired);
        }

        var trimmed = versionNo.Trim();
        if (trimmed.Length > VersionNoMaxLength)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.VersionTooLong)
                .WithData("maxLength", VersionNoMaxLength)
                .WithData("actualLength", trimmed.Length);
        }

        VersionNo = trimmed;
    }

    /// <summary>修改生效日期，null 表示不限定。</summary>
    public virtual void SetEffectiveDate(DateTime? effectiveDate)
    {
        EffectiveDate = effectiveDate;
    }

    /// <summary>新增明细行。仅 Draft 可改；子件不得为自身产品，用量必须为正，损耗率 0~1。</summary>
    public virtual BomLine AddLine(Guid lineId, Guid childMaterialId, decimal quantity, decimal lossRate = 0m, int bomLevel = 1)
    {
        EnsureEditable();

        if (childMaterialId == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.ChildMaterialRequired);
        }

        if (childMaterialId == ProductMaterialId)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.SelfReference)
                .WithData("materialId", childMaterialId);
        }

        EnsureQuantityValid(quantity);
        EnsureLossRateValid(lossRate);
        EnsureBomLevelValid(bomLevel);

        var line = new BomLine(lineId, Id, childMaterialId, quantity, lossRate, bomLevel);
        _lines.Add(line);
        return line;
    }

    /// <summary>移除明细行；不存在时抛业务异常。</summary>
    public virtual void RemoveLine(Guid lineId)
    {
        EnsureEditable();
        var line = FindLineOrThrow(lineId);
        _lines.Remove(line);
    }

    /// <summary>修改明细行单位用量。</summary>
    public virtual void ChangeLineQuantity(Guid lineId, decimal quantity)
    {
        EnsureEditable();
        EnsureQuantityValid(quantity);
        FindLineOrThrow(lineId).SetQuantity(quantity);
    }

    /// <summary>修改明细行损耗率。</summary>
    public virtual void ChangeLineLossRate(Guid lineId, decimal lossRate)
    {
        EnsureEditable();
        EnsureLossRateValid(lossRate);
        FindLineOrThrow(lineId).SetLossRate(lossRate);
    }

    /// <summary>修改明细行层级（仅展示用，展开算法以遍历深度为准）。</summary>
    public virtual void ChangeLineBomLevel(Guid lineId, int bomLevel)
    {
        EnsureEditable();
        EnsureBomLevelValid(bomLevel);
        FindLineOrThrow(lineId).SetBomLevel(bomLevel);
    }

    /// <summary>提交审批：Draft → PendingApproval，至少需一条明细。</summary>
    public virtual void Submit()
    {
        EnsureStatus(DocumentStatus.Draft, DocumentStatus.PendingApproval);

        if (_lines.Count == 0)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.LinesRequired);
        }

        Status = DocumentStatus.PendingApproval;
    }

    /// <summary>审批通过：PendingApproval → Approved。同一产品的生效唯一性由 BomManager 校验。</summary>
    public virtual void Approve()
    {
        EnsureStatus(DocumentStatus.PendingApproval, DocumentStatus.Approved);
        Status = DocumentStatus.Approved;
    }

    /// <summary>审批驳回：PendingApproval → Draft（D-M2-2 裁定补入）。</summary>
    public virtual void Reject()
    {
        EnsureStatus(DocumentStatus.PendingApproval, DocumentStatus.Draft);
        Status = DocumentStatus.Draft;
    }

    /// <summary>作废：非终态 → Voided，终态不可再变更。</summary>
    public virtual void Cancel()
    {
        if (Status == DocumentStatus.Voided || Status == DocumentStatus.Completed)
        {
            throw BuildStatusException(Status, DocumentStatus.Voided);
        }

        Status = DocumentStatus.Voided;
    }

    /// <summary>按 ID 查找明细行，未找到返回 null。</summary>
    public virtual BomLine? FindLine(Guid lineId)
    {
        return _lines.FirstOrDefault(l => l.Id == lineId);
    }

    /// <summary>明细行是否可编辑（仅 Draft 可改，需求文档 §11.1 已审批修改被拒）。</summary>
    public virtual bool IsEditable()
    {
        return Status == DocumentStatus.Draft;
    }

    /// <summary>非 Draft 状态禁止编辑明细。</summary>
    public virtual void EnsureEditable()
    {
        if (!IsEditable())
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.NotEditable)
                .WithData("status", Status.ToString());
        }
    }

    private BomLine FindLineOrThrow(Guid lineId)
    {
        var line = _lines.FirstOrDefault(l => l.Id == lineId);
        if (line == null)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.LineNotFound)
                .WithData("lineId", lineId);
        }

        return line;
    }

    private void EnsureStatus(DocumentStatus expected, DocumentStatus target)
    {
        if (Status != expected)
        {
            throw BuildStatusException(Status, target);
        }
    }

    private static BusinessException BuildStatusException(DocumentStatus current, DocumentStatus target)
    {
        return new BusinessException(MesDomainErrorCodes.Bom.InvalidStatusTransition)
            .WithData("currentStatus", current.ToString())
            .WithData("targetStatus", target.ToString());
    }

    private static void EnsureQuantityValid(decimal quantity)
    {
        if (quantity <= 0m)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.QuantityInvalid)
                .WithData("value", quantity);
        }
    }

    private static void EnsureLossRateValid(decimal lossRate)
    {
        if (lossRate < 0m || lossRate > 1m)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.LossRateInvalid)
                .WithData("value", lossRate);
        }
    }

    private static void EnsureBomLevelValid(int bomLevel)
    {
        if (bomLevel <= 0)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.BomLevelInvalid)
                .WithData("value", bomLevel);
        }
    }
}
