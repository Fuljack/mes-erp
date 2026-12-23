using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.Inventories;

/// <summary>入库记录应用服务契约（API规范.md §8.4：GET /api/app/inbound-records，只读）。</summary>
public interface IInboundRecordAppService : IApplicationService
{
    /// <summary>
    /// 入库记录分页列表：支持按来源类型 / 物料 / 仓库 / 来源单据号 / 批次号过滤，
    /// 缺省按创建时间倒序。
    /// </summary>
    Task<PagedResultDto<InboundRecordDto>> GetListAsync(GetInboundRecordsInput input);
}
