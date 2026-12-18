using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.Boms;

/// <summary>
/// BOM 明细（数据库设计.md §4.9，对应表 app_bom_lines）。
/// 聚合内子实体：只能经 <see cref="BomHeader"/> 访问与修改，
/// 数量与损耗率的领域校验在聚合根完成。
/// </summary>
public class BomLine : FullAuditedEntity<Guid>, IMultiTenant
{
    /// <summary>租户 ID，与所属 BOM 头一致。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>所属 BOM 头，外键指向 app_bom_headers.id（CASCADE）。</summary>
    public Guid HeaderId { get; private set; }

    /// <summary>子件物料，外键指向 app_materials.id（RESTRICT）。</summary>
    public Guid ChildMaterialId { get; private set; }

    /// <summary>单位用量：每 1 个父件消耗多少子件，numeric(18,4)。</summary>
    public decimal Quantity { get; private set; }

    /// <summary>损耗率，0.0500 表示 5%，numeric(5,4)。</summary>
    public decimal LossRate { get; private set; }

    /// <summary>层级，1 为直接子件；仅作展示，展开以实际遍历深度为准。</summary>
    public int BomLevel { get; private set; } = 1;

    protected BomLine()
    {
    }

    internal BomLine(Guid id, Guid headerId, Guid childMaterialId, decimal quantity, decimal lossRate, int bomLevel)
        : base(id)
    {
        HeaderId = headerId;
        ChildMaterialId = childMaterialId;
        Quantity = quantity;
        LossRate = lossRate;
        BomLevel = bomLevel;
    }

    internal void SetQuantity(decimal quantity)
    {
        if (quantity <= 0m)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.QuantityInvalid)
                .WithData("value", quantity);
        }

        Quantity = quantity;
    }

    internal void SetLossRate(decimal lossRate)
    {
        if (lossRate < 0m || lossRate > 1m)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.LossRateInvalid)
                .WithData("value", lossRate);
        }

        LossRate = lossRate;
    }

    internal void SetBomLevel(int bomLevel)
    {
        if (bomLevel <= 0)
        {
            throw new BusinessException(MesDomainErrorCodes.Bom.BomLevelInvalid)
                .WithData("value", bomLevel);
        }

        BomLevel = bomLevel;
    }
}
