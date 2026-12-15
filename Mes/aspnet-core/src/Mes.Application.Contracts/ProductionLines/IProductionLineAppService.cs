using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.ProductionLines;

/// <summary>
/// 产线应用服务契约（API规范.md §8.1 产线接口）。
/// </summary>
public interface IProductionLineAppService : IApplicationService
{
    /// <summary>分页查询产线列表，支持 WorkshopId / Filter 过滤与 Sorting 排序。</summary>
    Task<PagedResultDto<ProductionLineDto>> GetListAsync(GetProductionLinesInput input);

    /// <summary>按主键获取产线详情。</summary>
    Task<ProductionLineDto> GetAsync(Guid id);

    /// <summary>新增产线，车间不存在时返回 Mes:ProductionLine:WorkshopNotFound。</summary>
    Task<ProductionLineDto> CreateAsync(CreateUpdateProductionLineDto input);

    /// <summary>修改产线名称与所属车间。</summary>
    Task<ProductionLineDto> UpdateAsync(Guid id, CreateUpdateProductionLineDto input);

    /// <summary>删除产线。</summary>
    Task DeleteAsync(Guid id);
}
