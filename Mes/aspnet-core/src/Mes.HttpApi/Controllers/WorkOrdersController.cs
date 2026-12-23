using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Mes.Permissions;
using Mes.WorkOrders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.Application.Dtos;

namespace Mes.Controllers;

/// <summary>
/// 生产工单控制器（API规范.md §8.3）。
/// M3-S4 按 D-M3-2 沿用 <c>/api/app</c> 前缀，10 个端点全部收敛在本控制器：
/// CRUD 三项 + 领料明细查询 + 6 个流转动词子路径（release / cancel / issue / report / complete / close）。
/// 动词路径只承载状态流转，不接受整体实体覆盖式更新（API规范.md §3.2）。
/// </summary>
[RemoteService]
[Area("app")]
[Route("api/app/work-orders")]
[ApiExplorerSettings(GroupName = "m3-workorder")]
public class WorkOrdersController : MesController
{
    private readonly IWorkOrderAppService _workOrderAppService;

    /// <summary>构造函数注入。</summary>
    public WorkOrdersController(IWorkOrderAppService workOrderAppService)
    {
        _workOrderAppService = workOrderAppService;
    }

    /// <summary>
    /// 分页查询工单列表。支持 <c>Filter</c>（单号/产品编码名称模糊）、<c>status</c>、<c>lineId</c>、
    /// <c>plannedStartDateFrom</c> / <c>plannedStartDateTo</c> 区间过滤，<c>Sorting</c> 走字段白名单。
    /// </summary>
    /// <param name="input">查询参数，分页字段为 <c>SkipCount</c> / <c>MaxResultCount</c></param>
    /// <response code="200">成功，返回分页包装体（page / pageSize / totalCount / items）</response>
    /// <response code="400">排序字段非法，错误码 Mes:Querying:InvalidSorting</response>
    [HttpGet]
    [Authorize(MesPermissions.WorkOrders.Default)]
    public virtual Task<PagedResultDto<WorkOrderDto>> GetListAsync([FromQuery] GetWorkOrdersInput input)
    {
        return _workOrderAppService.GetListAsync(input);
    }

    /// <summary>
    /// 查询工单详情，含领料明细（<c>materials</c>）与报工记录（<c>reports</c>）。
    /// </summary>
    /// <param name="id">工单 ID</param>
    /// <response code="200">成功，返回工单详情</response>
    /// <response code="404">工单不存在，错误码 Mes:WorkOrder:NotFound</response>
    [HttpGet("{id}")]
    [Authorize(MesPermissions.WorkOrders.Default)]
    public virtual Task<WorkOrderDto> GetAsync(Guid id)
    {
        return _workOrderAppService.GetAsync(id);
    }

    /// <summary>
    /// 查询工单领料明细，含 <c>requiredQty</c> / <c>issuedQty</c> / <c>remainingQty</c>，不分页。
    /// </summary>
    /// <param name="id">工单 ID</param>
    /// <response code="200">成功，返回领料明细列表</response>
    /// <response code="404">工单不存在，错误码 Mes:WorkOrder:NotFound</response>
    [HttpGet("{id}/materials")]
    [Authorize(MesPermissions.WorkOrders.Default)]
    public virtual Task<List<WorkOrderMaterialDto>> GetMaterialsAsync(Guid id)
    {
        return _workOrderAppService.GetMaterialsAsync(id);
    }

    /// <summary>
    /// 创建工单：服务端取号（<c>orderNo</c> 可空，传入时按手工单号查重）、取生效 BOM 版本并展开生成领料明细，
    /// 初始状态 <c>Created</c>（D-M3-3：BOM 版本在创建时锁定）。
    /// </summary>
    /// <param name="input">创建参数</param>
    /// <response code="201">创建成功，返回工单详情</response>
    /// <response code="400">产品未指定、计划数量 ≤ 0、计划日期区间非法、无生效 BOM 版本、取号失败</response>
    /// <response code="409">单号重复，错误码 Mes:WorkOrder:OrderNoDuplicated</response>
    [HttpPost]
    [ProducesResponseType(typeof(WorkOrderDto), StatusCodes.Status201Created)]
    [Authorize(MesPermissions.WorkOrders.Manage)]
    public virtual Task<WorkOrderDto> CreateAsync(CreateWorkOrderDto input)
    {
        return _workOrderAppService.CreateAsync(input);
    }

    /// <summary>
    /// 下达工单：<c>Created</c> → <c>Released</c>，并复核创建时锁定的 BOM 版本仍为 <c>Approved</c>（D-M3-3）。
    /// </summary>
    /// <param name="id">工单 ID</param>
    /// <response code="200">下达成功，返回更新后的工单</response>
    /// <response code="404">工单不存在，错误码 Mes:WorkOrder:NotFound</response>
    /// <response code="409">当前状态不允许下达（Mes:WorkOrder:InvalidStateTransition）或锁定 BOM 版本已失效（Mes:WorkOrder:BomVersionObsolete）</response>
    [HttpPost("{id}/release")]
    [Authorize(MesPermissions.WorkOrders.Manage)]
    public virtual Task<WorkOrderDto> ReleaseAsync(Guid id)
    {
        return _workOrderAppService.ReleaseAsync(id);
    }

    /// <summary>
    /// 作废工单：<c>Created</c> / <c>Released</c> → <c>Cancelled</c>；<c>Completed</c> 需先走完工冲销。
    /// </summary>
    /// <param name="id">工单 ID</param>
    /// <response code="200">作废成功，返回更新后的工单</response>
    /// <response code="404">工单不存在，错误码 Mes:WorkOrder:NotFound</response>
    /// <response code="409">当前状态不允许作废，错误码 Mes:WorkOrder:InvalidStateTransition</response>
    [HttpPost("{id}/cancel")]
    [Authorize(MesPermissions.WorkOrders.Manage)]
    public virtual Task<WorkOrderDto> CancelAsync(Guid id)
    {
        return _workOrderAppService.CancelAsync(id);
    }

    /// <summary>
    /// 领料确认：按物料累加已领数量，仅 <c>Released</c> / <c>InProgress</c> 状态可调用。
    /// 领料不触发状态流转（<c>Released</c> → <c>InProgress</c> 由首次报工触发）；
    /// 库存账务扣减归 M4（D-M3-4），本接口只做数量累加。
    /// </summary>
    /// <param name="id">工单 ID</param>
    /// <param name="input">领料条目，<c>items</c> 不可为空</param>
    /// <response code="200">领料成功，返回更新后的工单</response>
    /// <response code="400">领料条目为空、数量 ≤ 0、物料不在领料明细内、物料重复</response>
    /// <response code="404">工单不存在，错误码 Mes:WorkOrder:NotFound</response>
    /// <remarks>领料仅累加 <c>issuedQty</c>，不触发状态流转，故不产生 409。</remarks>
    [HttpPost("{id}/issue")]
    [Authorize(MesPermissions.Production.Execute)]
    public virtual Task<WorkOrderDto> IssueAsync(Guid id, IssueWorkOrderDto input)
    {
        return _workOrderAppService.IssueAsync(id, input);
    }

    /// <summary>
    /// 报工：按工序（<c>stepId</c> 有值）或整体（<c>stepId</c> 为 null）归集工时与产量，
    /// 并回写工单 <c>actualHours</c> / <c>actualOutput</c> / <c>progressPercent</c>；首次报工自动进入 <c>InProgress</c>。
    /// </summary>
    /// <param name="id">工单 ID</param>
    /// <param name="input">报工参数，数量与工时不可为负</param>
    /// <response code="200">报工成功，返回更新后的工单</response>
    /// <response code="400">报工数量或工时为负，错误码 Mes:WorkOrder:InvalidReportQty</response>
    /// <response code="404">工单不存在（Mes:WorkOrder:NotFound）或工序不存在（Mes:ProcessStep:NotFound）</response>
    /// <response code="409">当前状态不允许报工，错误码 Mes:WorkOrder:InvalidStateTransition</response>
    [HttpPost("{id}/report")]
    [Authorize(MesPermissions.WorkOrders.Manage)]
    public virtual Task<WorkOrderDto> ReportAsync(Guid id, ReportWorkOrderDto input)
    {
        return _workOrderAppService.ReportAsync(id, input);
    }

    /// <summary>
    /// 完工入库：<c>InProgress</c> → <c>Completed</c>。前置条件为工序全部报工、实际产量达计划 95%、
    /// 领料已核销；通过后按入参 <c>warehouseId</c> 对产品物料入库 <c>actualOutput</c>（D-M4-17）。
    /// </summary>
    /// <param name="id">工单 ID</param>
    /// <param name="input">入库参数：<c>warehouseId</c> 必填，<c>batchNo</c> / <c>unitCost</c> 可空</param>
    /// <response code="200">完工成功，返回更新后的工单</response>
    /// <response code="400">存在未报工工序、产量低于阈值或领料未核销；入库仓缺失（Mes:Warehouse:NotFound）</response>
    /// <response code="404">工单不存在，错误码 Mes:WorkOrder:NotFound</response>
    /// <response code="409">当前状态不允许完工（Mes:WorkOrder:InvalidStateTransition）</response>
    [HttpPost("{id}/complete")]
    [Authorize(MesPermissions.Production.Execute)]
    public virtual Task<WorkOrderDto> CompleteAsync(Guid id, CompleteWorkOrderDto input)
    {
        return _workOrderAppService.CompleteAsync(id, input);
    }

    /// <summary>
    /// 关闭归档：<c>Completed</c> → <c>Closed</c>，终态不可再流转。
    /// </summary>
    /// <param name="id">工单 ID</param>
    /// <response code="200">归档成功，返回更新后的工单</response>
    /// <response code="404">工单不存在，错误码 Mes:WorkOrder:NotFound</response>
    /// <response code="409">当前状态不允许归档，错误码 Mes:WorkOrder:InvalidStateTransition</response>
    [HttpPost("{id}/close")]
    [Authorize(MesPermissions.WorkOrders.Manage)]
    public virtual Task<WorkOrderDto> CloseAsync(Guid id)
    {
        return _workOrderAppService.CloseAsync(id);
    }
}
