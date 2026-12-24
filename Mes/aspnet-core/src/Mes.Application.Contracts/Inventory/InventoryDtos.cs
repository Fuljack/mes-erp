using System;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Application.Dtos;

namespace Mes.Inventories;

/// <summary>
/// 库存台账 DTO（API规范.md §8.4：id / materialId / materialCode / warehouseId /
/// onHandQty / reservedQty / availableQty / lastUpdatedTime）。
/// 物料编码名称单位、仓库名称、安全库存阈值与低于阈值标记由应用层批量补齐。
/// </summary>
public class InventoryDto
{
    /// <summary>台账行 ID。</summary>
    public Guid Id { get; set; }

    /// <summary>物料 ID。</summary>
    public Guid MaterialId { get; set; }

    /// <summary>物料编码（冗余字段，应用层补齐）。</summary>
    public string? MaterialCode { get; set; }

    /// <summary>物料名称（冗余字段，应用层补齐）。</summary>
    public string? MaterialName { get; set; }

    /// <summary>物料计量单位（冗余字段，应用层补齐）。</summary>
    public string? MaterialUnit { get; set; }

    /// <summary>仓库 ID。</summary>
    public Guid WarehouseId { get; set; }

    /// <summary>仓库名称（冗余字段，应用层补齐）。</summary>
    public string? WarehouseName { get; set; }

    /// <summary>在库数量，4 位小数。</summary>
    public decimal OnHandQty { get; set; }

    /// <summary>已占用数量（D-M4-11：本期恒 0）。</summary>
    public decimal ReservedQty { get; set; }

    /// <summary>可用数量 = 在库 − 已占用（D-M4-11：数值上等于 OnHandQty）。</summary>
    public decimal AvailableQty { get; set; }

    /// <summary>物料安全库存阈值（冗余字段，应用层补齐；D-M4-12 判定依据）。</summary>
    public decimal SafetyStockQty { get; set; }

    /// <summary>是否低于安全库存（onHandQty &lt; safetyStockQty，D-M4-12）。</summary>
    public bool IsBelowSafetyStock { get; set; }

    /// <summary>台账最后变动时间。</summary>
    public DateTime LastUpdatedTime { get; set; }

    /// <summary>台账创建时间。</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>库存流水 DTO（入库、出库、红冲共表，按 <see cref="TransactionType"/> 区分）。</summary>
public class StockTransactionDto
{
    /// <summary>流水 ID。</summary>
    public Guid Id { get; set; }

    /// <summary>流水类型：Inbound / Outbound / Reversal。</summary>
    public TransactionType TransactionType { get; set; }

    /// <summary>物料 ID。</summary>
    public Guid MaterialId { get; set; }

    /// <summary>物料编码（冗余字段，应用层补齐）。</summary>
    public string? MaterialCode { get; set; }

    /// <summary>物料名称（冗余字段，应用层补齐）。</summary>
    public string? MaterialName { get; set; }

    /// <summary>物料计量单位（冗余字段，应用层补齐）。</summary>
    public string? MaterialUnit { get; set; }

    /// <summary>仓库 ID。</summary>
    public Guid WarehouseId { get; set; }

    /// <summary>仓库名称（冗余字段，应用层补齐）。</summary>
    public string? WarehouseName { get; set; }

    /// <summary>带符号变动量：入库为正、出库为负、红冲与原流水反向。</summary>
    public decimal Qty { get; set; }

    /// <summary>单位成本，可空（本期不参与成本核算）。</summary>
    public decimal? UnitCost { get; set; }

    /// <summary>关联单据号（工单号、单据号等）。</summary>
    public string? ReferenceDocNo { get; set; }

    /// <summary>被红冲的原流水 ID，非红冲流水为 null。</summary>
    public Guid? OriginalTransactionId { get; set; }

    /// <summary>调整原因 / 红冲原因（回归 4.9：原因在流水中可查看）。</summary>
    public string? Reason { get; set; }

    /// <summary>流水发生时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>入库记录 DTO（需求文档 §6.3：来源类型、来源单据号、批次号）。</summary>
public class InboundRecordDto
{
    /// <summary>入库记录 ID。</summary>
    public Guid Id { get; set; }

    /// <summary>来源类型：Production（生产入库）/ StocktakeGain（盘盈）/ Opening（期初）/ Adjustment（调整）。</summary>
    public InboundSourceType SourceType { get; set; }

    /// <summary>来源单据号。</summary>
    public string SourceDocNo { get; set; } = string.Empty;

    /// <summary>物料 ID。</summary>
    public Guid MaterialId { get; set; }

    /// <summary>物料编码（冗余字段，应用层补齐）。</summary>
    public string? MaterialCode { get; set; }

    /// <summary>物料名称（冗余字段，应用层补齐）。</summary>
    public string? MaterialName { get; set; }

    /// <summary>物料计量单位（冗余字段，应用层补齐）。</summary>
    public string? MaterialUnit { get; set; }

    /// <summary>仓库 ID。</summary>
    public Guid WarehouseId { get; set; }

    /// <summary>仓库名称（冗余字段，应用层补齐）。</summary>
    public string? WarehouseName { get; set; }

    /// <summary>入库数量（正数）。</summary>
    public decimal Qty { get; set; }

    /// <summary>批次号，可空。</summary>
    public string? BatchNo { get; set; }

    /// <summary>记录创建时间。</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>出库记录 DTO（去向类型与去向单据号）。</summary>
public class OutboundRecordDto
{
    /// <summary>出库记录 ID。</summary>
    public Guid Id { get; set; }

    /// <summary>去向类型：Production（生产领料）/ StocktakeLoss（盘亏）/ Opening（期初）/ Adjustment（调整）。</summary>
    public OutboundTargetType TargetType { get; set; }

    /// <summary>去向单据号。</summary>
    public string TargetDocNo { get; set; } = string.Empty;

    /// <summary>物料 ID。</summary>
    public Guid MaterialId { get; set; }

    /// <summary>物料编码（冗余字段，应用层补齐）。</summary>
    public string? MaterialCode { get; set; }

    /// <summary>物料名称（冗余字段，应用层补齐）。</summary>
    public string? MaterialName { get; set; }

    /// <summary>物料计量单位（冗余字段，应用层补齐）。</summary>
    public string? MaterialUnit { get; set; }

    /// <summary>仓库 ID。</summary>
    public Guid WarehouseId { get; set; }

    /// <summary>仓库名称（冗余字段，应用层补齐）。</summary>
    public string? WarehouseName { get; set; }

    /// <summary>出库数量（正数）。</summary>
    public decimal Qty { get; set; }

    /// <summary>记录创建时间。</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>库存台账列表查询入参（API规范.md §8.4，D-M4-12）。</summary>
public class GetInventoriesInput : PagedAndSortedResultRequestDto
{
    /// <summary>物料编码 / 名称模糊过滤。</summary>
    public string? Filter { get; set; }

    /// <summary>按物料精确过滤。</summary>
    public Guid? MaterialId { get; set; }

    /// <summary>按仓库精确过滤。</summary>
    public Guid? WarehouseId { get; set; }

    /// <summary>仅返回低于安全库存的台账行（onHandQty &lt; safetyStockQty，D-M4-12 的 JOIN 口径）。</summary>
    public bool? BelowSafetyStock { get; set; }
}

/// <summary>库存流水列表查询入参。</summary>
public class GetStockTransactionsInput : PagedAndSortedResultRequestDto
{
    /// <summary>按流水类型过滤。</summary>
    public TransactionType? Type { get; set; }

    /// <summary>按物料精确过滤。</summary>
    public Guid? MaterialId { get; set; }

    /// <summary>按仓库精确过滤。</summary>
    public Guid? WarehouseId { get; set; }

    /// <summary>按关联单据号模糊过滤。</summary>
    public string? ReferenceDocNo { get; set; }

    /// <summary>发生时间下限（含）。</summary>
    public DateTime? CreateTimeFrom { get; set; }

    /// <summary>发生时间上限（含）。</summary>
    public DateTime? CreateTimeTo { get; set; }
}

/// <summary>入库记录列表查询入参。</summary>
public class GetInboundRecordsInput : PagedAndSortedResultRequestDto
{
    /// <summary>按来源类型过滤。</summary>
    public InboundSourceType? SourceType { get; set; }

    /// <summary>按物料精确过滤。</summary>
    public Guid? MaterialId { get; set; }

    /// <summary>按仓库精确过滤。</summary>
    public Guid? WarehouseId { get; set; }

    /// <summary>按来源单据号模糊过滤。</summary>
    public string? SourceDocNo { get; set; }

    /// <summary>按批次号模糊过滤。</summary>
    public string? BatchNo { get; set; }
}

/// <summary>出库记录列表查询入参。</summary>
public class GetOutboundRecordsInput : PagedAndSortedResultRequestDto
{
    /// <summary>按去向类型过滤。</summary>
    public OutboundTargetType? TargetType { get; set; }

    /// <summary>按物料精确过滤。</summary>
    public Guid? MaterialId { get; set; }

    /// <summary>按仓库精确过滤。</summary>
    public Guid? WarehouseId { get; set; }

    /// <summary>按去向单据号模糊过滤。</summary>
    public string? TargetDocNo { get; set; }
}

/// <summary>盘点调整入参（API规范.md §8.4：POST /api/app/stock-transactions/adjust）。</summary>
public class StockAdjustInput
{
    /// <summary>盘点物料。</summary>
    [Required]
    public Guid MaterialId { get; set; }

    /// <summary>盘点仓库。</summary>
    [Required]
    public Guid WarehouseId { get; set; }

    /// <summary>实盘数量，不得为负（差额 = 实盘 − 在库）。</summary>
    public decimal CountedQty { get; set; }

    /// <summary>调整原因，可空。</summary>
    [StringLength(256)]
    public string? Reason { get; set; }
}

/// <summary>盘点调整结果：调整后的台账快照 + 本次凭证信息（差额为 0 时不生成凭证）。</summary>
public class StockAdjustResultDto
{
    /// <summary>台账行 ID。</summary>
    public Guid LedgerId { get; set; }

    /// <summary>物料 ID。</summary>
    public Guid MaterialId { get; set; }

    /// <summary>仓库 ID。</summary>
    public Guid WarehouseId { get; set; }

    /// <summary>调整后在库数量。</summary>
    public decimal OnHandQty { get; set; }

    /// <summary>已占用数量（本期恒 0）。</summary>
    public decimal ReservedQty { get; set; }

    /// <summary>调整后可用数量。</summary>
    public decimal AvailableQty { get; set; }

    /// <summary>带符号差额：盘盈为正、盘亏为负。</summary>
    public decimal Delta { get; set; }

    /// <summary>是否发生库存变动（差额为 0 时为 false）。</summary>
    public bool IsChanged { get; set; }

    /// <summary>本次生成的盘点单号，未变动时为 null。</summary>
    public string? DocumentNo { get; set; }

    /// <summary>本次写入的流水 ID，未变动时为 null。</summary>
    public Guid? TransactionId { get; set; }

    /// <summary>提示文案：无差额时返回本地化的「无差异」提示，否则为 null。</summary>
    public string? Message { get; set; }
}

/// <summary>红冲入参（M4-S6 补齐：<c>POST /api/app/stock-transactions/reversal</c>，回归 3.4.11）。</summary>
public class StockReverseInput
{
    /// <summary>被冲销的原流水 ID；同一流水只允许红冲一次。</summary>
    [Required]
    public Guid OriginalTransactionId { get; set; }

    /// <summary>红冲原因，可空。</summary>
    [StringLength(256)]
    public string? Reason { get; set; }
}

/// <summary>红冲结果：红冲后的台账快照 + 新生成的 Reversal 流水。</summary>
public class StockReverseResultDto
{
    /// <summary>台账行 ID。</summary>
    public Guid LedgerId { get; set; }

    /// <summary>物料 ID。</summary>
    public Guid MaterialId { get; set; }

    /// <summary>仓库 ID。</summary>
    public Guid WarehouseId { get; set; }

    /// <summary>红冲后在库数量（即回到原流水发生前的数值）。</summary>
    public decimal OnHandQty { get; set; }

    /// <summary>已占用数量（本期恒 0）。</summary>
    public decimal ReservedQty { get; set; }

    /// <summary>红冲后可用数量。</summary>
    public decimal AvailableQty { get; set; }

    /// <summary>红冲带符号变动量，与原流水反向。</summary>
    public decimal Delta { get; set; }

    /// <summary>红冲生成的单号。</summary>
    public string? DocumentNo { get; set; }

    /// <summary>本次写入的 Reversal 流水 ID。</summary>
    public Guid? TransactionId { get; set; }
}

/// <summary>
/// 库位 DTO（M4-S5，D-M4-2 / D-M4-20）：库位只作仓库下的主数据展示，不含任何库存数量。
/// </summary>
public class WarehouseLocationDto
{
    /// <summary>库位 ID。</summary>
    public Guid Id { get; set; }

    /// <summary>所属仓库 ID。</summary>
    public Guid WarehouseId { get; set; }

    /// <summary>所属仓库名称（冗余字段，应用层补齐）。</summary>
    public string? WarehouseName { get; set; }

    /// <summary>库位编码，同一仓库内唯一。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>库位名称，可空。</summary>
    public string? Name { get; set; }

    /// <summary>是否启用。</summary>
    public bool IsActive { get; set; }

    /// <summary>创建时间。</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>库位列表查询入参（只读，D-M4-20）。</summary>
public class GetWarehouseLocationsInput : PagedAndSortedResultRequestDto
{
    /// <summary>库位编码 / 名称模糊过滤。</summary>
    public string? Filter { get; set; }

    /// <summary>按仓库精确过滤。</summary>
    public Guid? WarehouseId { get; set; }

    /// <summary>按启用状态过滤。</summary>
    public bool? IsActive { get; set; }
}
