using System;

namespace Mes.Inventories;

/// <summary>
/// 领料出库（扣减）入参（需求文档 §3.6，M4-S2 交付物 #1）。
/// </summary>
/// <param name="MaterialId">领用物料。</param>
/// <param name="WarehouseId">领用仓库。</param>
/// <param name="Qty">领用数量，必须为正（内部转为负流水）。</param>
/// <param name="ReferenceDocNo">关联单据号（工单号等）。</param>
/// <param name="TargetType">出库去向，默认生产领料。</param>
/// <param name="UnitCost">单位成本，可空。</param>
public sealed record DeductInventoryInput(
    Guid MaterialId,
    Guid WarehouseId,
    decimal Qty,
    string ReferenceDocNo,
    OutboundTargetType TargetType = OutboundTargetType.Production,
    decimal? UnitCost = null);

/// <summary>
/// 完工入库入参（需求文档 §6.3，M4-S2 交付物 #2）。
/// 「冲减在制品」由 M3 侧在同一 UoW 内先行完成（D-M4-7，领域层不反向依赖 M3），
/// 本入参只承担库存侧的三件事：入库记录、入库流水、台账增加。
/// </summary>
/// <param name="MaterialId">入库物料（成品）。</param>
/// <param name="WarehouseId">入库仓库。</param>
/// <param name="Qty">入库数量（实际合格产量），必须为正。</param>
/// <param name="SourceDocNo">来源单据号（工单号）。</param>
/// <param name="SourceType">入库来源，默认生产入库。</param>
/// <param name="BatchNo">批次号，可空。</param>
/// <param name="UnitCost">单位成本，可空。</param>
public sealed record ReceiveInventoryInput(
    Guid MaterialId,
    Guid WarehouseId,
    decimal Qty,
    string SourceDocNo,
    InboundSourceType SourceType = InboundSourceType.Production,
    string? BatchNo = null,
    decimal? UnitCost = null);

/// <summary>
/// 盘点调整入参（M4-S2 交付物 #3，D-M4-8：不建调整单表，由 Adjustment 流水凭证承载）。
/// </summary>
/// <param name="MaterialId">盘点物料。</param>
/// <param name="WarehouseId">盘点仓库。</param>
/// <param name="CountedQty">实盘数量，不得为负；差额 = 实盘 − 在库。</param>
/// <param name="Reason">调整原因，随流水写入 app_stock_transactions.reason（回归 4.9：原因可在流水中查看）。</param>
public sealed record AdjustInventoryInput(
    Guid MaterialId,
    Guid WarehouseId,
    decimal CountedQty,
    string? Reason = null);

/// <summary>
/// 红冲入参（M4-S2 交付物 #4，D-M4-4）。
/// 「单据为 Completed 才可红冲」由调用方（掌握 M3 工单状态的应用层）判定后传入，
/// 领域层不反向依赖 M3（D-M4-7）。
/// </summary>
/// <param name="OriginalTransactionId">被冲销的原流水 ID。</param>
/// <param name="SourceDocumentCompleted">来源单据是否已完成（Completed）。</param>
/// <param name="Reason">红冲原因。</param>
public sealed record ReverseInventoryInput(
    Guid OriginalTransactionId,
    bool SourceDocumentCompleted,
    string? Reason = null);

/// <summary>
/// 库存操作的统一返回：操作后的台账快照 + 本次落库的凭证（差额为 0 时凭证为空）。
/// </summary>
/// <param name="LedgerId">台账行 ID。</param>
/// <param name="MaterialId">物料 ID。</param>
/// <param name="WarehouseId">仓库 ID。</param>
/// <param name="OnHandQty">操作后在库数量。</param>
/// <param name="ReservedQty">已占用数量（D-M4-11：本期恒 0）。</param>
/// <param name="Delta">本次带符号变动量，未发生变动为 0。</param>
/// <param name="IsChanged">是否发生了库存变动。</param>
/// <param name="DocumentNo">本次生成/引用的单据号，未变动时为 null。</param>
/// <param name="Transaction">写入的库存流水，未变动时为 null。</param>
/// <param name="InboundRecord">写入的入库记录，非入库场景为 null。</param>
/// <param name="OutboundRecord">写入的出库记录，非出库场景为 null。</param>
public sealed record InventoryOperationResult(
    Guid LedgerId,
    Guid MaterialId,
    Guid WarehouseId,
    decimal OnHandQty,
    decimal ReservedQty,
    decimal Delta,
    bool IsChanged,
    string? DocumentNo,
    StockTransaction? Transaction = null,
    InboundRecord? InboundRecord = null,
    OutboundRecord? OutboundRecord = null)
{
    /// <summary>可用量 = 在库 − 已占用（D-M4-11 下数值上等于 OnHandQty）。</summary>
    public decimal AvailableQty => OnHandQty - ReservedQty;
}
