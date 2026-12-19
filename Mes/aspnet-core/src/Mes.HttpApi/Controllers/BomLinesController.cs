using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;

namespace Mes.Controllers;

/// <summary>
/// BOM 明细子路径控制器（API规范.md §8.2）。
/// M2-S4 裁定 D-M2-1：明细不再暴露为独立资源 <c>/api/app/bom-lines</c>，
/// 读写入口只有本控制器的这一套子路径；明细是 BomHeader 聚合内子实体，
/// 业务规则由聚合（<c>EnsureEditable</c>）与 <c>BomManager</c> 保证。
/// Swagger 分组由 Host 的 <c>ModuleSwaggerPrefixes</c> 按路径前缀判定，<c>api/app</c> 归 m1-basic。
/// </summary>
[RemoteService]
[Area("app")]
[Route("api/app/bom-headers")]
public class BomLinesController : MesController
{
    private readonly IBomLineAppService _bomLineAppService;

    /// <summary>构造函数注入。</summary>
    public BomLinesController(IBomLineAppService bomLineAppService)
    {
        _bomLineAppService = bomLineAppService;
    }

    /// <summary>
    /// 查询指定 BOM 头下的明细，按层级、创建时间升序，不分页。
    /// </summary>
    /// <param name="headerId">BOM 头 ID</param>
    /// <response code="200">成功，返回明细列表</response>
    /// <response code="404">BOM 头不存在</response>
    [HttpGet("{headerId}/lines")]
    [Authorize(MesPermissions.Boms.Default)]
    public virtual Task<List<BomLineDto>> GetListAsync(Guid headerId)
    {
        return _bomLineAppService.GetListAsync(headerId);
    }

    /// <summary>
    /// 为指定 BOM 头追加一条明细。
    /// </summary>
    /// <param name="headerId">BOM 头 ID</param>
    /// <param name="input">明细内容</param>
    /// <response code="201">新增成功</response>
    /// <response code="400">子件不存在、形成环形引用、数量/损耗率非法</response>
    /// <response code="404">BOM 头不存在</response>
    /// <response code="409">BOM 非 Draft 状态（Mes:Bom:NotEditable）</response>
    [HttpPost("{headerId}/lines")]
    [ProducesResponseType(typeof(BomLineDto), StatusCodes.Status201Created)]
    [Authorize(MesPermissions.Boms.Manage)]
    public virtual Task<BomLineDto> CreateAsync(Guid headerId, CreateBomLineDto input)
    {
        return _bomLineAppService.CreateAsync(headerId, input);
    }

    /// <summary>
    /// 为指定 BOM 头批量追加明细，任一明细不合法则整批失败。
    /// </summary>
    /// <param name="headerId">BOM 头 ID</param>
    /// <param name="input">明细集合</param>
    /// <response code="201">整批新增成功</response>
    /// <response code="400">任一明细子件不存在、形成环形引用、数量/损耗率非法</response>
    /// <response code="404">BOM 头不存在</response>
    /// <response code="409">BOM 非 Draft 状态（Mes:Bom:NotEditable）</response>
    [HttpPost("{headerId}/lines/batch")]
    [ProducesResponseType(typeof(List<BomLineDto>), StatusCodes.Status201Created)]
    [Authorize(MesPermissions.Boms.Manage)]
    public virtual Task<List<BomLineDto>> CreateBatchAsync(Guid headerId, CreateBomLinesDto input)
    {
        return _bomLineAppService.CreateBatchAsync(headerId, input);
    }

    /// <summary>
    /// 修改指定明细的数量、损耗率与层级。
    /// </summary>
    /// <param name="headerId">BOM 头 ID</param>
    /// <param name="lineId">明细 ID</param>
    /// <param name="input">修改内容</param>
    /// <response code="200">修改成功</response>
    /// <response code="404">BOM 头或明细不存在</response>
    /// <response code="409">BOM 非 Draft 状态（Mes:Bom:NotEditable）</response>
    [HttpPut("{headerId}/lines/{lineId}")]
    [Authorize(MesPermissions.Boms.Manage)]
    public virtual Task<BomLineDto> UpdateAsync(Guid headerId, Guid lineId, UpdateBomLineDto input)
    {
        return _bomLineAppService.UpdateAsync(headerId, lineId, input);
    }

    /// <summary>
    /// 删除指定明细。
    /// </summary>
    /// <param name="headerId">BOM 头 ID</param>
    /// <param name="lineId">明细 ID</param>
    /// <response code="204">删除成功</response>
    /// <response code="404">BOM 头或明细不存在</response>
    /// <response code="409">BOM 非 Draft 状态（Mes:Bom:NotEditable）</response>
    [HttpDelete("{headerId}/lines/{lineId}")]
    [Authorize(MesPermissions.Boms.Manage)]
    public virtual Task DeleteAsync(Guid headerId, Guid lineId)
    {
        return _bomLineAppService.DeleteAsync(headerId, lineId);
    }
}
