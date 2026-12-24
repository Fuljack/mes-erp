using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Common;
using Mes.Permissions;
using Mes.Warehouses;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Mes.Inventories;

/// <summary>
/// 库位只读应用服务（M4-S5，D-M4-2 / D-M4-20）。
/// 库位是仓库下的主数据（拣货位与展示层级），台账与流水不补 <c>locationId</c>，
/// 因此本服务只提供列表查询；权限复用 M1 仓库查询权限点（D-M4-10），不新增权限点。
/// </summary>
[Authorize(MesPermissions.Warehouses.Default)]
public class WarehouseLocationAppService : MesAppService, IWarehouseLocationAppService
{
    private readonly IRepository<WarehouseLocation, Guid> _locationRepository;
    private readonly IRepository<Warehouse, Guid> _warehouseRepository;

    /// <summary>构造函数注入。</summary>
    public WarehouseLocationAppService(
        IRepository<WarehouseLocation, Guid> locationRepository,
        IRepository<Warehouse, Guid> warehouseRepository)
    {
        _locationRepository = locationRepository;
        _warehouseRepository = warehouseRepository;
    }

    /// <summary>
    /// 库位分页列表：过滤全部下推到数据库侧，保证 <c>totalCount</c> 与分页数据口径一致；
    /// 排序白名单见 <see cref="ApplySorting"/>，缺省按创建时间倒序。
    /// </summary>
    public virtual async Task<PagedResultDto<WarehouseLocationDto>> GetListAsync(GetWarehouseLocationsInput input)
    {
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);
        var query = await BuildQueryAsync(input);

        var totalCount = await _locationRepository.AsyncExecuter.CountAsync(query);

        var items = new List<WarehouseLocationDto>();
        if (totalCount > 0)
        {
            query = ApplySorting(query, input.Sorting);
            var rows = await _locationRepository.AsyncExecuter.ToListAsync(
                query.Skip(skipCount).Take(maxResultCount));

            items = await MapRowsAsync(rows);
        }

        return new PagedResultDto<WarehouseLocationDto>(totalCount, items);
    }

    /// <summary>构造库位查询，过滤条件全部下推数据库。</summary>
    private async Task<IQueryable<WarehouseLocation>> BuildQueryAsync(GetWarehouseLocationsInput input)
    {
        var query = await _locationRepository.GetQueryableAsync();

        var filter = MesQuerying.NormalizeFilter(input.Filter);
        if (filter != null)
        {
            query = query.Where(location =>
                location.Code.ToLower().Contains(filter) ||
                (location.Name != null && location.Name.ToLower().Contains(filter)));
        }

        if (input.WarehouseId.HasValue)
        {
            query = query.Where(location => location.WarehouseId == input.WarehouseId.Value);
        }

        if (input.IsActive.HasValue)
        {
            query = query.Where(location => location.IsActive == input.IsActive.Value);
        }

        return query;
    }

    /// <summary>
    /// 排序字段白名单：code / name / warehouseId / isActive / creationTime，
    /// 命中白名单外字段抛 <c>Mes:Querying:InvalidSorting</c>，缺省按创建时间倒序。
    /// </summary>
    private static IQueryable<WarehouseLocation> ApplySorting(IQueryable<WarehouseLocation> query, string? sorting)
    {
        IOrderedQueryable<WarehouseLocation>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "code" => query.ApplyOrder(ordered, location => location.Code, descending),
                "name" => query.ApplyOrder(ordered, location => location.Name, descending),
                "warehouseid" => query.ApplyOrder(ordered, location => location.WarehouseId, descending),
                "isactive" => query.ApplyOrder(ordered, location => location.IsActive, descending),
                "creationtime" => query.ApplyOrder(ordered, location => location.CreationTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.ApplyOrder(null, location => location.CreationTime, descending: true);
    }

    /// <summary>批量补齐仓库名称后映射库位 DTO（一次查库，避免 N+1）。</summary>
    private async Task<List<WarehouseLocationDto>> MapRowsAsync(IReadOnlyList<WarehouseLocation> rows)
    {
        var warehouseIds = rows.Select(location => location.WarehouseId).Distinct().ToList();
        var warehouses = await _warehouseRepository.LoadWarehousesAsync(warehouseIds);

        return rows.Select(location =>
        {
            var dto = new WarehouseLocationDto
            {
                Id = location.Id,
                WarehouseId = location.WarehouseId,
                Code = location.Code,
                Name = location.Name,
                IsActive = location.IsActive,
                CreationTime = location.CreationTime
            };

            if (warehouses.TryGetValue(location.WarehouseId, out var warehouse))
            {
                dto.WarehouseName = warehouse.Name;
            }

            return dto;
        }).ToList();
    }
}