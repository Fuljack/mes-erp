using System;
using Volo.Abp.Application.Dtos;

namespace Mes.Materials;

/// <summary>
/// 物料数据传输对象（API规范.md §8.1）。
/// </summary>
public class MaterialDto
{
    /// <summary>物料主键。</summary>
    public Guid Id { get; set; }

    /// <summary>物料编码，租户内唯一，最长 32 字符。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>物料名称，最长 128 字符。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>规格型号，最长 256 字符。</summary>
    public string? Spec { get; set; }

    /// <summary>计量单位，最长 16 字符。</summary>
    public string Unit { get; set; } = string.Empty;

    /// <summary>物料类别：RawMaterial / SemiFinished / FinishedGood。</summary>
    public MaterialCategory? Category { get; set; }

    /// <summary>默认仓库主键。</summary>
    public Guid? DefaultWarehouseId { get; set; }

    /// <summary>安全库存量，保留 4 位小数。</summary>
    public decimal SafetyStockQty { get; set; }

    /// <summary>是否启用。停用后不出现在列表筛选中、不可被工单下拉选择。</summary>
    public bool IsActive { get; set; }

    /// <summary>乐观锁并发戳，修改时须原样回传，旧值提交将返回 409。</summary>
    public string ConcurrencyStamp { get; set; } = string.Empty;

    /// <summary>创建时间。</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>
/// 新增 / 修改物料的请求体（API规范.md §8.1：POST / PUT）。
/// </summary>
public class CreateUpdateMaterialDto
{
    /// <summary>物料编码，必填，租户内唯一。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>物料名称，必填。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>规格型号。</summary>
    public string? Spec { get; set; }

    /// <summary>计量单位，必填。</summary>
    public string Unit { get; set; } = string.Empty;

    /// <summary>物料类别，可传枚举名 RawMaterial / SemiFinished / FinishedGood。</summary>
    public MaterialCategory? Category { get; set; }

    /// <summary>默认仓库主键。</summary>
    public Guid? DefaultWarehouseId { get; set; }

    /// <summary>安全库存量，不得为负数。</summary>
    public decimal SafetyStockQty { get; set; }

    /// <summary>是否启用，默认启用。</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>乐观锁并发戳，修改时传详情接口返回的值；不传表示不做并发校验（兼容旧调用）。</summary>
    public string? ConcurrencyStamp { get; set; }
}

/// <summary>
/// 物料列表查询参数（API规范.md §4.1 通用参数 + §8.1 Filter / category / isActive）。
/// </summary>
public class GetMaterialsInput : PagedAndSortedResultRequestDto
{
    /// <summary>关键字，对 code、name 做大小写不敏感的包含匹配。</summary>
    public string? Filter { get; set; }

    /// <summary>按物料类别过滤。</summary>
    public MaterialCategory? Category { get; set; }

    /// <summary>按启用状态过滤。</summary>
    public bool? IsActive { get; set; }
}
