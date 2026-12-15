using System;
using Volo.Abp.Application.Dtos;

namespace Mes.ProductionLines;

/// <summary>
/// 产线数据传输对象（API规范.md §8.1）。
/// </summary>
public class ProductionLineDto
{
    /// <summary>产线主键。</summary>
    public Guid Id { get; set; }

    /// <summary>产线名称，同一车间内唯一。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>所属车间主键。</summary>
    public Guid WorkshopId { get; set; }

    /// <summary>创建时间。</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>
/// 新增 / 修改产线的请求体。
/// </summary>
public class CreateUpdateProductionLineDto
{
    /// <summary>产线名称，必填，同一车间内唯一。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>所属车间主键，必填且必须存在。</summary>
    public Guid WorkshopId { get; set; }
}

/// <summary>
/// 产线列表查询参数（API规范.md §8.1：workshopId 过滤）。
/// </summary>
public class GetProductionLinesInput : PagedAndSortedResultRequestDto
{
    /// <summary>关键字，对 name 做大小写不敏感的包含匹配。</summary>
    public string? Filter { get; set; }

    /// <summary>按车间过滤；为空时返回全部产线。</summary>
    public Guid? WorkshopId { get; set; }
}
