using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.Materials;

/// <summary>
/// 物料主数据（数据库设计.md §4.1，对应表 app_materials）。
/// 聚合根：物料编码租户内唯一，停用后不可被工单选择。
/// </summary>
public class Material : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    /// <summary>租户 ID，NULL 表示宿主数据。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>物料编码，租户内唯一（uk_materials_tenant_code）。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>物料名称。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>规格型号。</summary>
    public string? Spec { get; set; }

    /// <summary>计量单位（张/个/千克）。</summary>
    public string Unit { get; set; } = string.Empty;

    /// <summary>物料类别，见 MaterialCategory。</summary>
    public MaterialCategory? Category { get; set; }

    /// <summary>默认仓库，外键指向 app_warehouses.id。</summary>
    public Guid? DefaultWarehouseId { get; set; }

    /// <summary>安全库存量，低于此值触发预警。</summary>
    public decimal SafetyStockQty { get; set; }

    /// <summary>是否启用，停用后不可被工单选择。</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>扩展属性（jsonb），仅承载非结构化、非查询条件的扩展内容。</summary>
    public string? ExtProperties { get; set; }

    /// <summary>乐观锁并发戳由 AggregateRoot 基类提供，随每次更新变化；写入旧值将触发并发冲突。</summary>

    /// <summary>物料编码最大长度（数据库设计.md varchar(32)）。</summary>
    public const int CodeMaxLength = 32;

    /// <summary>物料名称最大长度（数据库设计.md varchar(128)）。</summary>
    public const int NameMaxLength = 128;

    /// <summary>规格型号最大长度（数据库设计.md varchar(256)）。</summary>
    public const int SpecMaxLength = 256;

    /// <summary>计量单位最大长度（数据库设计.md varchar(16)）。</summary>
    public const int UnitMaxLength = 16;

    protected Material()
    {
    }

    public Material(Guid id, string code, string name, string unit)
        : base(id)
    {
        SetCode(code);
        ChangeName(name);
        ChangeUnit(unit);
        IsActive = true;
    }

    /// <summary>设置物料编码：非空、去首尾空白、长度校验。</summary>
    public virtual void SetCode(string code)
    {
        Code = NormalizeRequired(code, MesDomainErrorCodes.Material.CodeRequired, CodeMaxLength, MesDomainErrorCodes.Material.CodeTooLong);
    }

    /// <summary>修改物料名称，不允许为空。</summary>
    public virtual void ChangeName(string name)
    {
        Name = NormalizeRequired(name, MesDomainErrorCodes.Material.NameRequired, NameMaxLength);
    }

    /// <summary>修改规格型号，空白视为未填写。</summary>
    public virtual void ChangeSpecification(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            Spec = null;
            return;
        }

        var trimmed = spec.Trim();
        if (trimmed.Length > SpecMaxLength)
        {
            throw new BusinessException(MesDomainErrorCodes.Material.SpecTooLong)
                .WithData("maxLength", SpecMaxLength);
        }

        Spec = trimmed;
    }

    /// <summary>修改计量单位，不允许为空。</summary>
    public virtual void ChangeUnit(string unit)
    {
        Unit = NormalizeRequired(unit, MesDomainErrorCodes.Material.UnitRequired, UnitMaxLength);
    }

    /// <summary>修改物料类别。</summary>
    public virtual void ChangeCategory(MaterialCategory? category)
    {
        Category = category;
    }

    /// <summary>修改安全库存量，不允许为负数。</summary>
    public virtual void ChangeSafetyStock(decimal safetyStockQty)
    {
        if (safetyStockQty < 0)
        {
            throw new BusinessException(MesDomainErrorCodes.Material.SafetyStockNegative)
                .WithData("value", safetyStockQty);
        }

        SafetyStockQty = safetyStockQty;
    }

    /// <summary>
    /// 设置默认仓库；传入 null 或空 Guid 表示清除。
    /// 仓库是否存在属跨聚合校验，由 MaterialManager 负责。
    /// </summary>
    public virtual void SetDefaultWarehouse(Guid? warehouseId)
    {
        DefaultWarehouseId = warehouseId == Guid.Empty ? null : warehouseId;
    }

    /// <summary>启用物料，启用后可被工单选择。</summary>
    public virtual void Activate()
    {
        IsActive = true;
    }

    /// <summary>停用物料，停用后不可被工单选择。</summary>
    public virtual void Deactivate()
    {
        IsActive = false;
    }

    /// <summary>一次性写入物料可编辑字段（不含编码与状态，编码变更须走 MaterialManager 校验唯一性）。</summary>
    public virtual void ChangeBasicInfo(string name, string? spec, string unit, MaterialCategory? category)
    {
        ChangeName(name);
        ChangeSpecification(spec);
        ChangeUnit(unit);
        ChangeCategory(category);
    }

    /// <summary>写入扩展属性，空白视为未填写。</summary>
    public virtual void SetExtProperties(string? extProperties)
    {
        ExtProperties = string.IsNullOrWhiteSpace(extProperties) ? null : extProperties.Trim();
    }

    private static string NormalizeRequired(string value, string requiredErrorCode, int maxLength, string? tooLongErrorCode = null)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new BusinessException(requiredErrorCode);
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new BusinessException(tooLongErrorCode ?? requiredErrorCode)
                .WithData("maxLength", maxLength);
        }

        return trimmed;
    }
}
