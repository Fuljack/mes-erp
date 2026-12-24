using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.Inventories;

/// <summary>
/// 库存流水应用服务契约（API规范.md §8.4：GET /api/app/stock-transactions、
/// POST /api/app/stock-transactions/adjust）。流水不可改不可删，差错以红冲新流水表达。
/// </summary>
public interface IStockTransactionAppService : IApplicationService
{
    /// <summary>
    /// 流水分页列表：支持按类型 / 物料 / 仓库 / 关联单据号 / 发生时间区间过滤，
    /// 缺省按发生时间倒序（create_time DESC）。
    /// </summary>
    Task<PagedResultDto<StockTransactionDto>> GetListAsync(GetStockTransactionsInput input);

    /// <summary>
    /// 盘点调整：按实盘数量与在库数量差额生成 Adjustment 或盘点盈亏流水（D-M4-8），
    /// 差额为 0 时不写流水、不取号，仅返回台账快照。
    /// </summary>
    Task<StockAdjustResultDto> AdjustAsync(StockAdjustInput input);

    /// <summary>
    /// 红冲（D-M4-4）：对已完成来源单据的流水生成反向 <c>Reversal</c> 流水并回退台账，
    /// 台账回到原流水发生前的数值；同一流水二次红冲被拒（回归 3.4.11）。
    /// 「来源单据是否 Completed」由本层按关联单号查询后传给领域层，领域层不反向依赖 M3（D-M4-7）。
    /// </summary>
    Task<StockReverseResultDto> ReverseAsync(StockReverseInput input);
}
