using System;
using Volo.Abp.Application.Dtos;

namespace Mes.Warehouses;

/// <summary>
/// 仓库数据传输对象（API规范.md §8.1）。
/// </summary>
public class WarehouseDto
{
    /// <summary>仓库主键。</summary>
    public Guid Id { get; set; }

    /// <summary>仓库编码，租户内唯一。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>仓库名称。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>上级仓库主键，为空表示顶级仓库。</summary>
    public Guid? ParentId { get; set; }

    /// <summary>库位描述。</summary>
    public string? Location { get; set; }

    /// <summary>是否启用。</summary>
    public bool IsActive { get; set; }

    /// <summary>创建时间。</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>
/// 新增 / 修改仓库的请求体。
/// </summary>
public class CreateUpdateWarehouseDto
{
    /// <summary>仓库编码，必填，租户内唯一。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>仓库名称，必填。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>上级仓库主键；不得指向自己或形成循环层级。</summary>
    public Guid? ParentId { get; set; }

    /// <summary>库位描述。</summary>
    public string? Location { get; set; }

    /// <summary>是否启用，默认启用。</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// 仓库列表查询参数（Filter / parentId / isActive）。
/// </summary>
public class GetWarehousesInput : PagedAndSortedResultRequestDto
{
    /// <summary>关键字，对 code、name 做大小写不敏感的包含匹配。</summary>
    public string? Filter { get; set; }

    /// <summary>按上级仓库过滤。</summary>
    public Guid? ParentId { get; set; }

    /// <summary>按启用状态过滤。</summary>
    public bool? IsActive { get; set; }
}
