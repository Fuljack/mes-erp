using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Mes.Inventories;

/// <summary>
/// 库位只读应用服务契约（API规范.md §8.4，D-M4-20 / D-M4-2）。
/// 库位仅作仓库下的主数据（拣货位与展示层级），台账与流水不补 locationId，
/// 因此只提供列表查询，不提供增删改入口；权限复用 M1 仓库查询权限点（D-M4-10）。
/// 路由由 ABP 自动 API 生成：<c>GET /api/app/warehouse-locations</c>。
/// </summary>
public interface IWarehouseLocationAppService : IApplicationService
{
    /// <summary>
    /// 库位分页列表：支持编码 / 名称模糊过滤、仓库精确过滤、启用状态过滤，
    /// 排序白名单见实现（code / name / warehouseId / isActive / creationTime），缺省按创建时间倒序。
    /// </summary>
    Task<PagedResultDto<WarehouseLocationDto>> GetListAsync(GetWarehouseLocationsInput input);
}