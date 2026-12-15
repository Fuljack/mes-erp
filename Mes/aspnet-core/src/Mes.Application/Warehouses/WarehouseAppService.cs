using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;
using Mes.Common;
using Mes.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Mes.Warehouses;

/// <summary>
/// 仓库应用服务（API规范.md §8.1 仓库接口）。
/// 编码唯一、上级仓库存在性、层级循环、删除引用校验统一由 <see cref="WarehouseManager"/> 承担。
/// </summary>
[Authorize(MesPermissions.Warehouses.Default)]
public class WarehouseAppService : MesAppService, IWarehouseAppService
{
    private readonly IRepository<Warehouse, Guid> _warehouseRepository;
    private readonly WarehouseManager _warehouseManager;
    private readonly MesApplicationMappers _mappers;

    public WarehouseAppService(
        IRepository<Warehouse, Guid> warehouseRepository,
        WarehouseManager warehouseManager,
        MesApplicationMappers mappers)
    {
        _warehouseRepository = warehouseRepository;
        _warehouseManager = warehouseManager;
        _mappers = mappers;
    }

    /// <inheritdoc />
    public async Task<PagedResultDto<WarehouseDto>> GetListAsync(GetWarehousesInput input)
    {
        var query = await _warehouseRepository.GetQueryableAsync();

        var filter = MesQuerying.NormalizeFilter(input.Filter);
        if (filter != null)
        {
            query = query.Where(x => x.Code.ToLower().Contains(filter) || x.Name.ToLower().Contains(filter));
        }

        if (input.ParentId.HasValue)
        {
            query = query.Where(x => x.ParentId == input.ParentId.Value);
        }

        if (input.IsActive.HasValue)
        {
            query = query.Where(x => x.IsActive == input.IsActive.Value);
        }

        var totalCount = await AsyncExecuter.CountAsync(query);
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);

        var items = await AsyncExecuter.ToListAsync(
            Sort(query, input.Sorting).Skip(skipCount).Take(maxResultCount));

        return new PagedResultDto<WarehouseDto>(
            totalCount,
            items.Select(_mappers.MapToWarehouseDto).ToList());
    }

    /// <inheritdoc />
    public async Task<WarehouseDto> GetAsync(Guid id)
    {
        var warehouse = await _warehouseRepository.GetAsync(id);
        return _mappers.MapToWarehouseDto(warehouse);
    }

    /// <inheritdoc />
    [ProducesResponseType(typeof(WarehouseDto), StatusCodes.Status201Created)]
    [Authorize(MesPermissions.Warehouses.Manage)]
    public async Task<WarehouseDto> CreateAsync(CreateUpdateWarehouseDto input)
    {
        var warehouse = await _warehouseManager.CreateAsync(input.Code, input.Name, input.Location, input.ParentId);

        if (!input.IsActive)
        {
            warehouse.Deactivate();
            await _warehouseRepository.UpdateAsync(warehouse);
        }

        return _mappers.MapToWarehouseDto(warehouse);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Warehouses.Manage)]
    public async Task<WarehouseDto> UpdateAsync(Guid id, CreateUpdateWarehouseDto input)
    {
        var warehouse = await _warehouseRepository.GetAsync(id);

        if (!string.Equals(warehouse.Code, input.Code, StringComparison.Ordinal))
        {
            await _warehouseManager.ChangeCodeAsync(warehouse, input.Code);
        }

        if (!string.Equals(warehouse.Name, input.Name, StringComparison.Ordinal))
        {
            warehouse.ChangeName(input.Name);
        }

        if (!string.Equals(warehouse.Location, input.Location, StringComparison.Ordinal))
        {
            warehouse.SetLocation(input.Location);
        }

        if (warehouse.ParentId != input.ParentId)
        {
            await _warehouseManager.ChangeParentAsync(warehouse, input.ParentId);
        }

        if (input.IsActive)
        {
            warehouse.Activate();
        }
        else
        {
            warehouse.Deactivate();
        }

        await _warehouseRepository.UpdateAsync(warehouse);

        return _mappers.MapToWarehouseDto(warehouse);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Warehouses.Manage)]
    public async Task DeleteAsync(Guid id)
    {
        var warehouse = await _warehouseRepository.GetAsync(id);
        await _warehouseManager.DeleteAsync(warehouse);
    }

    private static IOrderedQueryable<Warehouse> Sort(IQueryable<Warehouse> query, string? sorting)
    {
        IOrderedQueryable<Warehouse>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "code" => query.ApplyOrder(ordered, x => x.Code, descending),
                "name" => query.ApplyOrder(ordered, x => x.Name, descending),
                "location" => query.ApplyOrder(ordered, x => x.Location, descending),
                "isactive" => query.ApplyOrder(ordered, x => x.IsActive, descending),
                "creationtime" => query.ApplyOrder(ordered, x => x.CreationTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.OrderByDescending(x => x.CreationTime);
    }
}
