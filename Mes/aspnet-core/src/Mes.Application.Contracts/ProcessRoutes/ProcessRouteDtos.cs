using System;
using Volo.Abp.Application.Dtos;

namespace Mes.ProcessRoutes;

/// <summary>
/// 工艺路线数据传输对象（API规范.md §8.1）。
/// </summary>
public class ProcessRouteDto
{
    /// <summary>工艺路线主键。</summary>
    public Guid Id { get; set; }

    /// <summary>绑定的产品物料主键。</summary>
    public Guid ProductMaterialId { get; set; }

    /// <summary>工艺路线名称，租户内唯一。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>工艺路线说明。</summary>
    public string? Description { get; set; }

    /// <summary>创建时间。</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>
/// 新增 / 修改工艺路线的请求体。
/// </summary>
public class CreateUpdateProcessRouteDto
{
    /// <summary>绑定的产品物料主键，必填且必须存在。</summary>
    public Guid ProductMaterialId { get; set; }

    /// <summary>工艺路线名称，必填，租户内唯一。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>工艺路线说明。</summary>
    public string? Description { get; set; }
}

/// <summary>
/// 工艺路线列表查询参数（API规范.md §8.1：Filter / productMaterialId）。
/// </summary>
public class GetProcessRoutesInput : PagedAndSortedResultRequestDto
{
    /// <summary>关键字，对 name 做大小写不敏感的包含匹配。</summary>
    public string? Filter { get; set; }

    /// <summary>按产品物料过滤。</summary>
    public Guid? ProductMaterialId { get; set; }
}
