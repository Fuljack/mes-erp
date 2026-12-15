using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.Warehouses;

/// <summary>
/// 仓库应用服务契约（API规范.md §8.1 仓库接口）。
/// </summary>
public interface IWarehouseAppService : IApplicationService
{
    /// <summary>分页查询仓库列表，支持 Filter / ParentId / IsActive 过滤与 Sorting 排序。</summary>
    Task<PagedResultDto<WarehouseDto>> GetListAsync(GetWarehousesInput input);

    /// <summary>按主键获取仓库详情。</summary>
    Task<WarehouseDto> GetAsync(Guid id);

    /// <summary>新增仓库，编码重复时返回 Mes:Warehouse:CodeDuplicated。</summary>
    Task<WarehouseDto> CreateAsync(CreateUpdateWarehouseDto input);

    /// <summary>修改仓库；上级仓库变更时校验存在性与层级循环。</summary>
    Task<WarehouseDto> UpdateAsync(Guid id, CreateUpdateWarehouseDto input);

    /// <summary>删除仓库；存在下级仓库或被物料引用时返回 Mes:Warehouse:InUse。</summary>
    Task DeleteAsync(Guid id);
}
