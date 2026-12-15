using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.ProcessRoutes;

/// <summary>
/// 工艺路线应用服务契约（API规范.md §8.1 工艺路线接口）。
/// 工序为工艺路线聚合内的子实体，其读写入口统一收敛到本服务，
/// 由显式控制器 <c>ProcessRouteStepsController</c> 映射到 /api/app/process-routes/{id}/steps（D13/D3）。
/// </summary>
public interface IProcessRouteAppService : IApplicationService
{
    /// <summary>分页查询工艺路线列表，支持 Filter / ProductMaterialId 过滤与 Sorting 排序。</summary>
    Task<PagedResultDto<ProcessRouteDto>> GetListAsync(GetProcessRoutesInput input);

    /// <summary>按主键获取工艺路线详情。</summary>
    Task<ProcessRouteDto> GetAsync(Guid id);

    /// <summary>新增工艺路线；产品物料必填且必须存在。</summary>
    Task<ProcessRouteDto> CreateAsync(CreateUpdateProcessRouteDto input);

    /// <summary>修改工艺路线绑定的产品物料、名称与说明。</summary>
    Task<ProcessRouteDto> UpdateAsync(Guid id, CreateUpdateProcessRouteDto input);

    /// <summary>删除工艺路线及其工序（删除前经 ProcessRouteManager.EnsureCanBeDeletedAsync 校验引用）。</summary>
    Task DeleteAsync(Guid id);

    /// <summary>
    /// 查询指定工艺路线的工序列表（API规范.md §8.1 #26），按 sequenceNo 升序、不分页。
    /// 该端点仅由显式控制器映射到 /api/app/process-routes/{id}/steps，不生成约定式端点。
    /// </summary>
    [RemoteService(IsEnabled = false)]
    Task<ListResultDto<ProcessStepDto>> GetStepsAsync(Guid id);

    /// <summary>
    /// 为指定工艺路线追加工序（API规范.md §8.1 #27）。
    /// 序号可由客户端指定（D15），与既有工序冲突时返回 Mes:ProcessStep:SequenceDuplicated；未传时取当前最大序号 +1。
    /// 该端点仅由显式控制器映射到 /api/app/process-routes/{id}/steps，不生成约定式端点。
    /// </summary>
    [RemoteService(IsEnabled = false)]
    Task<ProcessStepDto> CreateStepAsync(Guid id, CreateUpdateProcessStepDto input);
}
