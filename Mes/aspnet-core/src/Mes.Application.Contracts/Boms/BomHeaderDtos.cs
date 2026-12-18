using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Mes.Boms;

/// <summary>
/// BOM 头数据传输对象（API规范.md §8.2）。
/// </summary>
public class BomHeaderDto
{
    /// <summary>BOM 头主键。</summary>
    public Guid Id { get; set; }

    /// <summary>父件（产品）物料 ID。</summary>
    public Guid ProductMaterialId { get; set; }

    /// <summary>父件（产品）物料编码，由应用层补齐。</summary>
    public string? ProductMaterialCode { get; set; }

    /// <summary>父件（产品）物料名称，由应用层补齐。</summary>
    public string? ProductMaterialName { get; set; }

    /// <summary>版本号，如 V1.0，同租户同产品内唯一。</summary>
    public string VersionNo { get; set; } = string.Empty;

    /// <summary>生效日期，null 表示不限定生效时间。</summary>
    public DateTime? EffectiveDate { get; set; }

    /// <summary>单据状态：Draft / PendingApproval / Approved / Voided。</summary>
    public DocumentStatus Status { get; set; }

    /// <summary>明细行数（详情与列表均返回，供列表页展示）。</summary>
    public int LineCount { get; set; }

    /// <summary>明细行；列表查询不加载（空集合），详情返回全量。</summary>
    public List<BomLineDto> Lines { get; set; } = new();

    /// <summary>创建时间。</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>
/// 新增 / 修改 BOM 头的请求体（API规范.md §8.2：POST / PUT）。
/// </summary>
public class CreateUpdateBomHeaderDto
{
    /// <summary>父件（产品）物料 ID，必填且必须存在。</summary>
    public Guid ProductMaterialId { get; set; }

    /// <summary>版本号，必填，最长 16 字符，同租户同产品内唯一。</summary>
    public string VersionNo { get; set; } = string.Empty;

    /// <summary>生效日期，null 表示不限定。</summary>
    public DateTime? EffectiveDate { get; set; }
}

/// <summary>
/// BOM 头列表查询参数（API规范.md §4.1 通用参数 + §8.2 Filter / productMaterialId / status）。
/// </summary>
public class GetBomHeadersInput : PagedAndSortedResultRequestDto
{
    /// <summary>关键字，对版本号、父件（产品）物料编码/名称做大小写不敏感的包含匹配。</summary>
    public string? Filter { get; set; }

    /// <summary>按父件（产品）物料过滤。</summary>
    public Guid? ProductMaterialId { get; set; }

    /// <summary>按单据状态过滤。</summary>
    public DocumentStatus? Status { get; set; }
}
