using Microsoft.AspNetCore.Http;
using System;
using System.Threading.Tasks;
using Mes.Permissions;
using Mes.ProcessRoutes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.Application.Dtos;

namespace Mes.Controllers;

/// <summary>
/// 工艺路线工序子路径控制器（API规范.md §8.1 #26 / #27）。
/// M1-S4 D13/D3：工序不再暴露独立资源，工序的读写入口只有本控制器的这一套子路径；
/// 工序是 ProcessRoute 聚合内子实体，业务规则由聚合与 <see cref="ProcessRouteManager"/> 保证。
/// </summary>
[RemoteService]
[Area("app")]
[Route("api/app/process-routes")]
[ApiExplorerSettings(GroupName = "m1-basic")]
public class ProcessRouteStepsController : MesController
{
    private readonly IProcessRouteAppService _processRouteAppService;

    public ProcessRouteStepsController(IProcessRouteAppService processRouteAppService)
    {
        _processRouteAppService = processRouteAppService;
    }

    /// <summary>
    /// 查询指定工艺路线下的工序，按 sequenceNo 升序，不分页。
    /// </summary>
    /// <param name="id">工艺路线 ID</param>
    /// <response code="200">成功，data 为工序列表（仅含 items）</response>
    /// <response code="404">工艺路线不存在</response>
    [HttpGet("{id}/steps")]
    [Authorize(MesPermissions.ProcessRoutes.Default)]
    public virtual Task<ListResultDto<ProcessStepDto>> GetAsync(Guid id)
    {
        return _processRouteAppService.GetStepsAsync(id);
    }

    /// <summary>
    /// 为指定工艺路线追加工序。序号可由客户端传入（D15），与既有工序冲突返回 Mes:ProcessStep:SequenceDuplicated；未传时取当前最大序号 +1。
    /// </summary>
    /// <param name="id">工艺路线 ID</param>
    /// <param name="input">工序内容</param>
    /// <response code="201">追加工序成功</response>
    /// <response code="400">序号非法/重复、工序名称为空、标准工时为负</response>
    /// <response code="404">工艺路线不存在</response>
    [HttpPost("{id}/steps")]
    [ProducesResponseType(typeof(ProcessStepDto), StatusCodes.Status201Created)]
    [Authorize(MesPermissions.ProcessRoutes.Manage)]
    public virtual Task<ProcessStepDto> CreateAsync(Guid id, CreateUpdateProcessStepDto input)
    {
        return _processRouteAppService.CreateStepAsync(id, input);
    }
}
