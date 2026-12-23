using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Materials;
using Mes.Warehouses;
using Volo.Abp.Domain.Repositories;

namespace Mes.Inventories;

/// <summary>
/// 库存应用层映射辅助：台账 / 流水 / 入库 / 出库记录上的物料与仓库冗余字段在应用层一次查库批量补齐，
/// 禁止逐行查询造成 N+1（M4-S0 §S3 第 5 项）。物料装载复用 <c>Mes.Boms.BomMappingHelper</c> 的批量口径。
/// </summary>
internal static class InventoryMappingHelper
{
    /// <summary>按仓库 ID 集合批量装载仓库，返回 ID → 仓库字典（不存在的 ID 不在字典中）。</summary>
    public static async Task<Dictionary<Guid, Warehouse>> LoadWarehousesAsync(
        this IRepository<Warehouse, Guid> warehouseRepository,
        IEnumerable<Guid> warehouseIds)
    {
        var ids = warehouseIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, Warehouse>();
        }

        var warehouses = await warehouseRepository.GetListAsync(w => ids.Contains(w.Id));
        return warehouses.ToDictionary(w => w.Id, w => w);
    }

    /// <summary>映射台账并补齐物料编码名称单位、仓库名称与安全库存标记（D-M4-12）。</summary>
    public static InventoryDto MapInventory(
        this MesApplicationMappers mappers,
        InventoryLedger ledger,
        IReadOnlyDictionary<Guid, Material> materials,
        IReadOnlyDictionary<Guid, Warehouse> warehouses)
    {
        var dto = mappers.MapToInventoryDto(ledger);

        if (materials.TryGetValue(ledger.MaterialId, out var material))
        {
            dto.MaterialCode = material.Code;
            dto.MaterialName = material.Name;
            dto.MaterialUnit = material.Unit;
            dto.SafetyStockQty = material.SafetyStockQty;
            dto.IsBelowSafetyStock = ledger.OnHandQty < material.SafetyStockQty;
        }

        if (warehouses.TryGetValue(ledger.WarehouseId, out var warehouse))
        {
            dto.WarehouseName = warehouse.Name;
        }

        return dto;
    }

    /// <summary>映射库存流水并补齐物料与仓库冗余字段。</summary>
    public static StockTransactionDto MapTransaction(
        this MesApplicationMappers mappers,
        StockTransaction transaction,
        IReadOnlyDictionary<Guid, Material> materials,
        IReadOnlyDictionary<Guid, Warehouse> warehouses)
    {
        var dto = mappers.MapToStockTransactionDto(transaction);

        if (materials.TryGetValue(transaction.MaterialId, out var material))
        {
            dto.MaterialCode = material.Code;
            dto.MaterialName = material.Name;
            dto.MaterialUnit = material.Unit;
        }

        if (warehouses.TryGetValue(transaction.WarehouseId, out var warehouse))
        {
            dto.WarehouseName = warehouse.Name;
        }

        return dto;
    }

    /// <summary>映射入库记录并补齐物料与仓库冗余字段。</summary>
    public static InboundRecordDto MapInboundRecord(
        this MesApplicationMappers mappers,
        InboundRecord record,
        IReadOnlyDictionary<Guid, Material> materials,
        IReadOnlyDictionary<Guid, Warehouse> warehouses)
    {
        var dto = mappers.MapToInboundRecordDto(record);

        if (materials.TryGetValue(record.MaterialId, out var material))
        {
            dto.MaterialCode = material.Code;
            dto.MaterialName = material.Name;
            dto.MaterialUnit = material.Unit;
        }

        if (warehouses.TryGetValue(record.WarehouseId, out var warehouse))
        {
            dto.WarehouseName = warehouse.Name;
        }

        return dto;
    }

    /// <summary>映射出库记录并补齐物料与仓库冗余字段。</summary>
    public static OutboundRecordDto MapOutboundRecord(
        this MesApplicationMappers mappers,
        OutboundRecord record,
        IReadOnlyDictionary<Guid, Material> materials,
        IReadOnlyDictionary<Guid, Warehouse> warehouses)
    {
        var dto = mappers.MapToOutboundRecordDto(record);

        if (materials.TryGetValue(record.MaterialId, out var material))
        {
            dto.MaterialCode = material.Code;
            dto.MaterialName = material.Name;
            dto.MaterialUnit = material.Unit;
        }

        if (warehouses.TryGetValue(record.WarehouseId, out var warehouse))
        {
            dto.WarehouseName = warehouse.Name;
        }

        return dto;
    }
}
