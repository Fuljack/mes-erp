using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.Inventories;

/// <summary>出库记录应用服务契约（API规范.md §8.4：GET /api/app/outbound-records，只读）。</summary>
public interface IOutboundRecordAppService : IApplicationService
{
    /// <summary>
    /// 出库记录分页列表：支持按去向类型 / 物料 / 仓库 / 去向单据号过滤，
    /// 缺省按创建时间倒序。
    /// </summary>
    Task<PagedResultDto<OutboundRecordDto>> GetListAsync(GetOutboundRecordsInput input);
}
