using System.Threading.Tasks;
using Mes.Inventories;
using Mes.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.Application.Dtos;

namespace Mes.Controllers;

/// <summary>
/// 库存流水控制器（API规范.md §8.4，M4-S4）。
/// 流水只读不可改、不可删，差错以红冲新流水表达，因此本控制器只提供列表查询、盘点调整与红冲三个端点：
/// GET <c>/api/app/stock-transactions</c>、POST <c>/api/app/stock-transactions/adjust</c>、
/// POST <c>/api/app/stock-transactions/reversal</c>。
/// 台账（<c>/api/app/inventories</c>）、入库记录（<c>/api/app/inbound-records</c>）、
/// 出库记录（<c>/api/app/outbound-records</c>）走 ABP 自动 API，不在此重复暴露。
/// </summary>
[RemoteService]
[Area("app")]
[Route("api/app/stock-transactions")]
[ApiExplorerSettings(GroupName = "m4-inventory")]
public class StockTransactionsController : MesController
{
    private readonly IStockTransactionAppService _stockTransactionAppService;

    /// <summary>构造函数注入。</summary>
    public StockTransactionsController(IStockTransactionAppService stockTransactionAppService)
    {
        _stockTransactionAppService = stockTransactionAppService;
    }

    /// <summary>
    /// 分页查询库存流水。支持 <c>type</c>（流水类型）、<c>materialId</c>、<c>warehouseId</c>、
    /// <c>referenceDocNo</c>（关联单据号模糊）、<c>createTimeFrom</c> / <c>createTimeTo</c> 时间区间过滤，
    /// <c>Sorting</c> 走字段白名单，缺省按发生时间倒序。
    /// </summary>
    /// <param name="input">查询参数，分页字段为 <c>SkipCount</c> / <c>MaxResultCount</c></param>
    /// <response code="200">成功，返回分页包装体（page / pageSize / totalCount / items）</response>
    /// <response code="400">排序字段非法，错误码 Mes:Querying:InvalidSorting</response>
    [HttpGet]
    [Authorize(MesPermissions.Inventories.Default)]
    public virtual Task<PagedResultDto<StockTransactionDto>> GetListAsync([FromQuery] GetStockTransactionsInput input)
    {
        return _stockTransactionAppService.GetListAsync(input);
    }

    /// <summary>
    /// 盘点调整：服务端按 <c>countedQty - onHandQty</c> 计算差额，差额非 0 时生成
    /// <c>Adjustment</c> 流水（<c>referenceDocNo</c> 为 SA 前缀盘点单号，D-M4-8）并同步台账；
    /// 差额为 0 时不写流水、不取号，返回当前台账快照并在 <c>message</c> 中附「盘点无差异」提示，HTTP 仍为 200。
    /// </summary>
    /// <param name="input">盘点参数：物料、仓库、实盘数量、调整原因</param>
    /// <response code="200">成功，返回调整后台账快照与凭证信息</response>
    /// <response code="400">实盘数量为负（Mes:Inventory:InvalidAdjustQty）或数量精度越界（Mes:Inventory:InvalidQty）</response>
    /// <response code="404">物料在该仓库无台账，错误码 Mes:Inventory:LedgerNotFound</response>
    /// <response code="409">台账被并发修改（Mes:Inventory:ConcurrencyConflict）或扣减后为负（Mes:Inventory:NegativeOnHand）</response>
    [HttpPost("adjust")]
    [Authorize(MesPermissions.Inventories.Adjust)]
    public virtual Task<StockAdjustResultDto> AdjustAsync([FromBody] StockAdjustInput input)
    {
        return _stockTransactionAppService.AdjustAsync(input);
    }

    /// <summary>
    /// 红冲：对来源单据已 <c>Completed</c> 的流水生成反向 <c>Reversal</c> 流水，台账回到原流水发生前的数值。
    /// 同一流水只允许红冲一次，已被红冲过的流水再次提交被拒。
    /// </summary>
    /// <param name="input">红冲参数：被冲销的原流水 ID、红冲原因</param>
    /// <response code="200">成功，返回红冲后台账快照与 Reversal 流水</response>
    /// <response code="400">原流水不存在，错误码 Mes:Inventory:OriginalTransactionMissing</response>
    /// <response code="409">来源单据未完成、原流水本身是红冲流水或已红冲过，错误码 Mes:Inventory:ReversalNotAllowed</response>
    /// <response code="403">当前账号无库存盘点调整权限</response>
    [HttpPost("reversal")]
    [Authorize(MesPermissions.Inventories.Adjust)]
    public virtual Task<StockReverseResultDto> ReverseAsync([FromBody] StockReverseInput input)
    {
        return _stockTransactionAppService.ReverseAsync(input);
    }
}
