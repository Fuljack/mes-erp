using Mes.Boms;
using Mes.Inventories;
using Mes.Materials;
using Mes.ProcessRoutes;
using Mes.ProductionLines;
using Mes.Warehouses;
using Mes.WorkOrders;
using Mes.Workshops;
using Riok.Mapperly.Abstractions;
using Volo.Abp.Mapperly;

namespace Mes;

/// <summary>
/// 应用层对象映射配置，基于 Mapperly 源生成（docs/模块化开发步骤确认.md §2 S3 门禁要求）。
/// 约定：只映射 DTO 声明的成员，实体侧多出的成员（ExtraProperties、ConcurrencyStamp 等）忽略。
/// BOM 头/明细的物料编码、名称、单位在实体上不存在，由应用层查库补齐，
/// 因此对应目标成员以 <see cref="MapperIgnoreTargetAttribute"/> 显式排除。
/// </summary>
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
public partial class MesApplicationMappers
{
    /// <summary>物料实体映射为物料 DTO。</summary>
    public partial MaterialDto MapToMaterialDto(Material material);

    /// <summary>仓库实体映射为仓库 DTO。</summary>
    public partial WarehouseDto MapToWarehouseDto(Warehouse warehouse);

    /// <summary>车间实体映射为车间 DTO。</summary>
    public partial WorkshopDto MapToWorkshopDto(Workshop workshop);

    /// <summary>产线实体映射为产线 DTO。</summary>
    public partial ProductionLineDto MapToProductionLineDto(ProductionLine productionLine);

    /// <summary>工艺路线实体映射为工艺路线 DTO。</summary>
    public partial ProcessRouteDto MapToProcessRouteDto(ProcessRoute processRoute);

    /// <summary>工序实体映射为工序 DTO。</summary>
    public partial ProcessStepDto MapToProcessStepDto(ProcessStep processStep);

    /// <summary>BOM 头实体映射为 BOM 头 DTO（明细与物料冗余字段由应用层填充）。</summary>
    [MapperIgnoreTarget(nameof(BomHeaderDto.ProductMaterialCode))]
    [MapperIgnoreTarget(nameof(BomHeaderDto.ProductMaterialName))]
    [MapperIgnoreTarget(nameof(BomHeaderDto.LineCount))]
    [MapperIgnoreTarget(nameof(BomHeaderDto.Lines))]
    public partial BomHeaderDto MapToBomHeaderDto(BomHeader bomHeader);

    /// <summary>BOM 明细行实体映射为明细行 DTO（子件物料冗余字段由应用层填充）。</summary>
    [MapperIgnoreTarget(nameof(BomLineDto.ChildMaterialCode))]
    [MapperIgnoreTarget(nameof(BomLineDto.ChildMaterialName))]
    [MapperIgnoreTarget(nameof(BomLineDto.ChildMaterialUnit))]
    public partial BomLineDto MapToBomLineDto(BomLine bomLine);

    /// <summary>工单实体映射为工单 DTO（物料/路线/产线冗余字段与明细集合由应用层填充）。</summary>
    [MapperIgnoreTarget(nameof(WorkOrderDto.ProductMaterialCode))]
    [MapperIgnoreTarget(nameof(WorkOrderDto.ProductMaterialName))]
    [MapperIgnoreTarget(nameof(WorkOrderDto.BomVersionNo))]
    [MapperIgnoreTarget(nameof(WorkOrderDto.RouteName))]
    [MapperIgnoreTarget(nameof(WorkOrderDto.AssignedLineName))]
    [MapperIgnoreTarget(nameof(WorkOrderDto.ProgressPercent))]
    [MapperIgnoreTarget(nameof(WorkOrderDto.MaterialCount))]
    [MapperIgnoreTarget(nameof(WorkOrderDto.ReportCount))]
    [MapperIgnoreTarget(nameof(WorkOrderDto.Materials))]
    [MapperIgnoreTarget(nameof(WorkOrderDto.Reports))]
    public partial WorkOrderDto MapToWorkOrderDto(WorkOrder workOrder);

    /// <summary>工单领料明细映射为明细 DTO（物料冗余字段由应用层填充）。</summary>
    [MapperIgnoreTarget(nameof(WorkOrderMaterialDto.MaterialCode))]
    [MapperIgnoreTarget(nameof(WorkOrderMaterialDto.MaterialName))]
    [MapperIgnoreTarget(nameof(WorkOrderMaterialDto.MaterialUnit))]
    public partial WorkOrderMaterialDto MapToWorkOrderMaterialDto(WorkOrderMaterial material);

    /// <summary>报工记录映射为报工 DTO（工序名称由应用层按路线补齐）。</summary>
    [MapperIgnoreTarget(nameof(WorkOrderReportDto.StepName))]
    public partial WorkOrderReportDto MapToWorkOrderReportDto(WorkOrderReport report);

    /// <summary>库存台账映射为台账 DTO（物料 / 仓库冗余字段与安全库存标记由应用层批量补齐）。</summary>
    [MapperIgnoreTarget(nameof(InventoryDto.MaterialCode))]
    [MapperIgnoreTarget(nameof(InventoryDto.MaterialName))]
    [MapperIgnoreTarget(nameof(InventoryDto.MaterialUnit))]
    [MapperIgnoreTarget(nameof(InventoryDto.WarehouseName))]
    [MapperIgnoreTarget(nameof(InventoryDto.SafetyStockQty))]
    [MapperIgnoreTarget(nameof(InventoryDto.IsBelowSafetyStock))]
    public partial InventoryDto MapToInventoryDto(InventoryLedger ledger);

    /// <summary>库存流水映射为流水 DTO（物料 / 仓库冗余字段由应用层批量补齐）。</summary>
    [MapperIgnoreTarget(nameof(StockTransactionDto.MaterialCode))]
    [MapperIgnoreTarget(nameof(StockTransactionDto.MaterialName))]
    [MapperIgnoreTarget(nameof(StockTransactionDto.MaterialUnit))]
    [MapperIgnoreTarget(nameof(StockTransactionDto.WarehouseName))]
    public partial StockTransactionDto MapToStockTransactionDto(StockTransaction transaction);

    /// <summary>入库记录映射为入库记录 DTO（物料 / 仓库冗余字段由应用层批量补齐）。</summary>
    [MapperIgnoreTarget(nameof(InboundRecordDto.MaterialCode))]
    [MapperIgnoreTarget(nameof(InboundRecordDto.MaterialName))]
    [MapperIgnoreTarget(nameof(InboundRecordDto.MaterialUnit))]
    [MapperIgnoreTarget(nameof(InboundRecordDto.WarehouseName))]
    public partial InboundRecordDto MapToInboundRecordDto(InboundRecord inboundRecord);

    /// <summary>出库记录映射为出库记录 DTO（物料 / 仓库冗余字段由应用层批量补齐）。</summary>
    [MapperIgnoreTarget(nameof(OutboundRecordDto.MaterialCode))]
    [MapperIgnoreTarget(nameof(OutboundRecordDto.MaterialName))]
    [MapperIgnoreTarget(nameof(OutboundRecordDto.MaterialUnit))]
    [MapperIgnoreTarget(nameof(OutboundRecordDto.WarehouseName))]
    public partial OutboundRecordDto MapToOutboundRecordDto(OutboundRecord outboundRecord);
}
