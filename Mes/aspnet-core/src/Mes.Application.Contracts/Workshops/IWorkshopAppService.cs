using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.Workshops;

/// <summary>
/// 车间应用服务契约（API规范.md §8.1 车间接口）。
/// </summary>
public interface IWorkshopAppService : IApplicationService
{
    /// <summary>分页查询车间列表，支持 Filter 过滤与 Sorting 排序。</summary>
    Task<PagedResultDto<WorkshopDto>> GetListAsync(GetWorkshopsInput input);

    /// <summary>按主键获取车间详情。</summary>
    Task<WorkshopDto> GetAsync(Guid id);

    /// <summary>新增车间，名称重复时返回 Mes:Workshop:NameDuplicated。</summary>
    Task<WorkshopDto> CreateAsync(CreateUpdateWorkshopDto input);

    /// <summary>修改车间名称与位置。</summary>
    Task<WorkshopDto> UpdateAsync(Guid id, CreateUpdateWorkshopDto input);

    /// <summary>删除车间；车间下仍有产线时返回 Mes:Workshop:InUse。</summary>
    Task DeleteAsync(Guid id);
}
