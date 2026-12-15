using System;
using Volo.Abp.Application.Dtos;

namespace Mes.Workshops;

/// <summary>
/// 车间数据传输对象（API规范.md §8.1）。
/// </summary>
public class WorkshopDto
{
    /// <summary>车间主键。</summary>
    public Guid Id { get; set; }

    /// <summary>车间名称，租户内唯一。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>车间位置描述。</summary>
    public string? Location { get; set; }

    /// <summary>创建时间。</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>
/// 新增 / 修改车间的请求体。
/// </summary>
public class CreateUpdateWorkshopDto
{
    /// <summary>车间名称，必填，租户内唯一。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>车间位置描述。</summary>
    public string? Location { get; set; }
}

/// <summary>
/// 车间列表查询参数。
/// </summary>
public class GetWorkshopsInput : PagedAndSortedResultRequestDto
{
    /// <summary>关键字，对 name 做大小写不敏感的包含匹配。</summary>
    public string? Filter { get; set; }
}
