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
}
