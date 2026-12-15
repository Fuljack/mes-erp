using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.Materials;

/// <summary>
/// 物料应用服务契约（API规范.md §8.1 物料接口）。
/// </summary>
public interface IMaterialAppService : IApplicationService
{
    /// <summary>分页查询物料列表，支持 Filter / Category / IsActive 过滤与 Sorting 排序。</summary>
    Task<PagedResultDto<MaterialDto>> GetListAsync(GetMaterialsInput input);

    /// <summary>按主键获取物料详情。</summary>
    Task<MaterialDto> GetAsync(Guid id);

    /// <summary>新增物料，编码重复或默认仓库不存在时返回业务错误。</summary>
    Task<MaterialDto> CreateAsync(CreateUpdateMaterialDto input);

    /// <summary>修改物料；修改编码时校验租户内唯一。</summary>
    Task<MaterialDto> UpdateAsync(Guid id, CreateUpdateMaterialDto input);

    /// <summary>删除物料；被工艺路线引用时返回 Mes:Material:InUse。</summary>
    Task DeleteAsync(Guid id);
}
