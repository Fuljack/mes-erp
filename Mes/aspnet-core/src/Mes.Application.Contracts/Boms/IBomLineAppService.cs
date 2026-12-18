using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Mes.Boms;

/// <summary>
/// BOM 明细行应用服务契约（API规范.md §8.2：/api/app/bom-headers/{id}/lines）。
/// 明细为聚合内子实体，全部改动经 <see cref="BomHeader"/> 聚合根完成。
/// </summary>
public interface IBomLineAppService : IApplicationService
{
    /// <summary>查询指定 BOM 头的明细行列表。</summary>
    Task<List<BomLineDto>> GetListAsync(Guid headerId);

    /// <summary>新增单条明细行；仅 Draft 可改，子件不存在或成环时返回业务错误。</summary>
    Task<BomLineDto> CreateAsync(Guid headerId, CreateBomLineDto input);

    /// <summary>批量新增明细行；任一行失败整体回滚。</summary>
    Task<List<BomLineDto>> CreateBatchAsync(Guid headerId, CreateBomLinesDto input);

    /// <summary>修改明细行的用量 / 损耗率 / 层级。</summary>
    Task<BomLineDto> UpdateAsync(Guid headerId, Guid lineId, UpdateBomLineDto input);

    /// <summary>删除明细行。</summary>
    Task DeleteAsync(Guid headerId, Guid lineId);
}
