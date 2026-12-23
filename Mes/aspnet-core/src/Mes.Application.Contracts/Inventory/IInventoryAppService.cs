using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.Inventories;

/// <summary>
/// 库存台账应用服务契约（API规范.md §8.4：GET /api/app/inventories）。
/// 台账只读：数量由领料、完工入库与盘点调整驱动，不提供直接改数量入口。
/// </summary>
public interface IInventoryAppService : IApplicationService
{
    /// <summary>
    /// 台账分页列表：支持物料编码名称模糊过滤、物料 / 仓库精确过滤、
    /// 低于安全库存过滤（D-M4-12 的 JOIN 口径），缺省按创建时间倒序。
    /// </summary>
    Task<PagedResultDto<InventoryDto>> GetListAsync(GetInventoriesInput input);
}
