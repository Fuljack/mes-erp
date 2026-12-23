using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.Common;
using Mes.Materials;
using Mes.Permissions;
using Mes.Warehouses;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Mes.Inventories;

/// <summary>
/// 库存台账应用服务（M4-S3）。
/// 台账只读：数量变动全部由领域层 <see cref="InventoryManager"/> 承接，
/// 本层只做筛选、排序、分页与冗余字段补齐，不提供直接改数量的入口。
/// </summary>
[Authorize(MesPermissions.Inventories.Default)]
public class InventoryAppService : MesAppService, IInventoryAppService
{
    private readonly IRepository<InventoryLedger, Guid> _ledgerRepository;
    private readonly IRepository<Material, Guid> _materialRepository;
    private readonly IRepository<Warehouse, Guid> _warehouseRepository;
    private readonly MesApplicationMappers _mappers;

    public InventoryAppService(
        IRepository<InventoryLedger, Guid> ledgerRepository,
        IRepository<Material, Guid> materialRepository,
        IRepository<Warehouse, Guid> warehouseRepository,
        MesApplicationMappers mappers)
    {
        _ledgerRepository = ledgerRepository;
        _materialRepository = materialRepository;
        _warehouseRepository = warehouseRepository;
        _mappers = mappers;
    }

    /// <summary>
    /// 台账分页列表。物料编码 / 名称过滤与低于安全库存过滤（D-M4-12）均在数据库侧按
    /// 台账 JOIN 物料完成，保证 <c>totalCount</c> 与分页数据口径一致；
    /// 排序白名单见 <see cref="ApplySorting"/>，缺省按创建时间倒序。
    /// </summary>
    public virtual async Task<PagedResultDto<InventoryDto>> GetListAsync(GetInventoriesInput input)
    {
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);
        var query = await BuildJoinedQueryAsync(input);

        var totalCount = await _ledgerRepository.AsyncExecuter.CountAsync(query);

        var items = new List<InventoryDto>();
        if (totalCount > 0)
        {
            query = ApplySorting(query, input.Sorting);
            var rows = await _ledgerRepository.AsyncExecuter.ToListAsync(
                query.Skip(skipCount).Take(maxResultCount));

            items = await MapRowsAsync(rows);
        }

        return new PagedResultDto<InventoryDto>(totalCount, items);
    }

    /// <summary>按台账 JOIN 物料的只读查询，并把查询条件全部下推到数据库侧。</summary>
    private async Task<IQueryable<InventoryRow>> BuildJoinedQueryAsync(GetInventoriesInput input)
    {
        var ledgerQuery = await _ledgerRepository.GetQueryableAsync();
        var materialQuery = await _materialRepository.GetQueryableAsync();

        var query = ledgerQuery.Join(
            materialQuery,
            ledger => ledger.MaterialId,
            material => material.Id,
            (ledger, material) => new InventoryRow { Ledger = ledger, Material = material });

        var filter = MesQuerying.NormalizeFilter(input.Filter);
        if (filter != null)
        {
            query = query.Where(row =>
                row.Material.Code.ToLower().Contains(filter) ||
                row.Material.Name.ToLower().Contains(filter));
        }

        if (input.MaterialId.HasValue)
        {
            query = query.Where(row => row.Ledger.MaterialId == input.MaterialId.Value);
        }

        if (input.WarehouseId.HasValue)
        {
            query = query.Where(row => row.Ledger.WarehouseId == input.WarehouseId.Value);
        }

        if (input.BelowSafetyStock == true)
        {
            // D-M4-12：低于安全库存 = 在库数量 < 物料安全库存阈值（不在应用层内存过滤，避免破坏分页总数）
            query = query.Where(row => row.Ledger.OnHandQty < row.Material.SafetyStockQty);
        }

        return query;
    }

    /// <summary>
    /// 排序字段白名单：materialCode / materialName / onHandQty / reservedQty / availableQty /
    /// safetyStockQty / lastUpdatedTime / creationTime（另兼容 materialId / warehouseId），
    /// 命中白名单外字段抛 <c>Mes:Querying:InvalidSorting</c>，缺省按创建时间倒序。
    /// </summary>
    private static IQueryable<InventoryRow> ApplySorting(IQueryable<InventoryRow> query, string? sorting)
    {
        IOrderedQueryable<InventoryRow>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "materialcode" => query.ApplyOrder(ordered, row => row.Material.Code, descending),
                "materialname" => query.ApplyOrder(ordered, row => row.Material.Name, descending),
                "materialid" => query.ApplyOrder(ordered, row => row.Ledger.MaterialId, descending),
                "warehouseid" => query.ApplyOrder(ordered, row => row.Ledger.WarehouseId, descending),
                "onhandqty" => query.ApplyOrder(ordered, row => row.Ledger.OnHandQty, descending),
                "reservedqty" => query.ApplyOrder(ordered, row => row.Ledger.ReservedQty, descending),
                "availableqty" => query.ApplyOrder(ordered, row => row.Ledger.AvailableQty, descending),
                "safetystockqty" => query.ApplyOrder(ordered, row => row.Material.SafetyStockQty, descending),
                "lastupdatedtime" => query.ApplyOrder(ordered, row => row.Ledger.LastUpdatedTime, descending),
                "creationtime" => query.ApplyOrder(ordered, row => row.Ledger.CreationTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.ApplyOrder(null, row => row.Ledger.CreationTime, descending: true);
    }

    /// <summary>批量补齐仓库名称后映射台账 DTO（物料已在 JOIN 查询中带出，不再二次查库）。</summary>
    private async Task<List<InventoryDto>> MapRowsAsync(IReadOnlyList<InventoryRow> rows)
    {
        var warehouseIds = rows.Select(row => row.Ledger.WarehouseId).Distinct().ToList();
        var warehouses = await _warehouseRepository.LoadWarehousesAsync(warehouseIds);

        var materials = rows
            .Select(row => row.Material)
            .GroupBy(material => material.Id)
            .ToDictionary(group => group.Key, group => group.First());

        return rows
            .Select(row => _mappers.MapInventory(row.Ledger, materials, warehouses))
            .ToList();
    }

    /// <summary>台账 JOIN 物料的投影载体，仅用于本服务内部查询与排序。</summary>
    internal sealed class InventoryRow
    {
        /// <summary>台账行。</summary>
        public InventoryLedger Ledger { get; set; } = default!;

        /// <summary>台账行对应物料（提供编码、名称、单位与安全库存阈值）。</summary>
        public Material Material { get; set; } = default!;
    }
}
