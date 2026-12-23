using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Application.Dtos;

namespace Mes.WorkOrders;

/// <summary>
/// 工单数据传输对象（API规范.md §8.3 / 数据库设计.md §4.10）。
/// 物料编码、名称、单位，BOM 版本号，工艺路线与产线名称在实体上不存在，
/// 由应用层批量查库补齐（见 <see cref="MesApplicationMappers.MapToWorkOrderDto"/> 的忽略声明）。
/// </summary>
public class WorkOrderDto
{
    /// <summary>工单主键。</summary>
    public Guid Id { get; set; }

    /// <summary>工单号（<c>WO + yyyyMMdd + 5 位流水</c>，生成后不可变）。</summary>
    public string OrderNo { get; set; } = string.Empty;

    /// <summary>产品物料 ID。</summary>
    public Guid ProductMaterialId { get; set; }

    /// <summary>产品物料编码（应用层补齐）。</summary>
    public string? ProductMaterialCode { get; set; }

    /// <summary>产品物料名称（应用层补齐）。</summary>
    public string? ProductMaterialName { get; set; }

    /// <summary>创建时锁定的 BOM 版本 ID（D-M3-3）。</summary>
    public Guid BomHeaderId { get; set; }

    /// <summary>锁定的 BOM 版本号（应用层补齐）。</summary>
    public string? BomVersionNo { get; set; }

    /// <summary>工艺路线 ID，可空（未绑定路线时按工单整体报工）。</summary>
    public Guid? RouteId { get; set; }

    /// <summary>工艺路线名称（应用层补齐）。</summary>
    public string? RouteName { get; set; }

    /// <summary>计划产量。</summary>
    public decimal PlannedQty { get; set; }

    /// <summary>计划开始日期。</summary>
    public DateTime PlannedStartDate { get; set; }

    /// <summary>计划结束日期。</summary>
    public DateTime PlannedEndDate { get; set; }

    /// <summary>工单状态。</summary>
    public WorkOrderStatus Status { get; set; }

    /// <summary>指派产线 ID，可空。</summary>
    public Guid? AssignedLineId { get; set; }

    /// <summary>指派产线名称（应用层补齐）。</summary>
    public string? AssignedLineName { get; set; }

    /// <summary>累计实际工时（报工回写，需求文档 §12.2）。</summary>
    public decimal ActualHours { get; set; }

    /// <summary>累计实际产出（仅合格数累加，D-M3-6）。</summary>
    public decimal ActualOutput { get; set; }

    /// <summary>进度百分比（<c>ActualOutput / PlannedQty × 100</c>，保留两位小数）。</summary>
    public decimal ProgressPercent { get; set; }

    /// <summary>领料明细条数（列表页展示，不返回明细本体）。</summary>
    public int MaterialCount { get; set; }

    /// <summary>报工记录条数（列表页展示，不返回记录本体）。</summary>
    public int ReportCount { get; set; }

    /// <summary>领料明细（仅详情与写操作回执填充，列表页为空）。</summary>
    public List<WorkOrderMaterialDto> Materials { get; set; } = new();

    /// <summary>报工记录（仅详情与写操作回执填充，列表页为空）。</summary>
    public List<WorkOrderReportDto> Reports { get; set; } = new();

    /// <summary>创建时间。</summary>
    public DateTime CreationTime { get; set; }
}

/// <summary>
/// 工单领料明细 DTO（API规范.md §8.3：<c>requiredQty</c> / <c>issuedQty</c> / <c>remainingQty</c>）。
/// 明细是工单聚合内子实体，无独立写入口，全部经工单动词端点维护。
/// </summary>
public class WorkOrderMaterialDto
{
    /// <summary>明细行主键。</summary>
    public Guid Id { get; set; }

    /// <summary>所属工单 ID。</summary>
    public Guid WorkOrderId { get; set; }

    /// <summary>来源 BOM 明细行 ID（版本追溯）。</summary>
    public Guid BomLineId { get; set; }

    /// <summary>物料 ID。</summary>
    public Guid MaterialId { get; set; }

    /// <summary>物料编码（应用层补齐）。</summary>
    public string? MaterialCode { get; set; }

    /// <summary>物料名称（应用层补齐）。</summary>
    public string? MaterialName { get; set; }

    /// <summary>物料单位（应用层补齐）。</summary>
    public string? MaterialUnit { get; set; }

    /// <summary>应领数量（展开用量 × 计划产量）。</summary>
    public decimal RequiredQty { get; set; }

    /// <summary>已领数量。</summary>
    public decimal IssuedQty { get; set; }

    /// <summary>待领数量（不落库，按应领减已领计算）。</summary>
    public decimal RemainingQty { get; set; }
}

/// <summary>工单报工记录 DTO（D-M3-6：<c>scrapQty</c> 为 <c>defectiveQty</c> 子集）。</summary>
public class WorkOrderReportDto
{
    /// <summary>报工记录主键。</summary>
    public Guid Id { get; set; }

    /// <summary>所属工单 ID。</summary>
    public Guid WorkOrderId { get; set; }

    /// <summary>工序 ID，为空表示按工单整体报工（需求文档 §12.2）。</summary>
    public Guid? StepId { get; set; }

    /// <summary>工序名称（应用层按路线工序补齐）。</summary>
    public string? StepName { get; set; }

    /// <summary>本次工时。</summary>
    public decimal ActualHours { get; set; }

    /// <summary>合格数量。</summary>
    public decimal QualifiedQty { get; set; }

    /// <summary>不良数量。</summary>
    public decimal DefectiveQty { get; set; }

    /// <summary>报废数量（计入不良数子集，不计入实际产出）。</summary>
    public decimal ScrapQty { get; set; }

    /// <summary>报工时间。</summary>
    public DateTime ReportTime { get; set; }

    /// <summary>报工人 ID，可空。</summary>
    public Guid? ReporterId { get; set; }
}

/// <summary>
/// 创建工单请求体（API规范.md §8.3）。创建时按产品取生效 BOM 版本并展开生成领料明细，
/// 无生效版本返回 <c>Mes:Bom:NoActiveVersion</c>（D-M3-3）。
/// </summary>
public class CreateWorkOrderDto
{
    /// <summary>产品物料 ID。</summary>
    public Guid ProductMaterialId { get; set; }

    /// <summary>计划产量，必须大于 0。</summary>
    public decimal PlannedQty { get; set; }

    /// <summary>计划开始日期。</summary>
    public DateTime PlannedStartDate { get; set; }

    /// <summary>计划结束日期，不得早于计划开始日期。</summary>
    public DateTime PlannedEndDate { get; set; }

    /// <summary>工艺路线 ID，可空。</summary>
    public Guid? RouteId { get; set; }

    /// <summary>指派产线 ID，可空（未指派时不占产线）。</summary>
    public Guid? AssignedLineId { get; set; }

    /// <summary>工单号，留空时由单据编号规则生成；显式传入时需租户内唯一。</summary>
    public string? OrderNo { get; set; }
}

/// <summary>工单列表查询参数（API规范.md §8.3：Filter / status / lineId / 计划开始日期区间）。</summary>
public class GetWorkOrdersInput : PagedAndSortedResultRequestDto
{
    /// <summary>关键字，匹配工单号与产品物料编码/名称。</summary>
    public string? Filter { get; set; }

    /// <summary>按状态过滤。</summary>
    public WorkOrderStatus? Status { get; set; }

    /// <summary>按指派产线过滤。</summary>
    public Guid? LineId { get; set; }

    /// <summary>计划开始日期下限（含）。</summary>
    public DateTime? PlannedStartDateFrom { get; set; }

    /// <summary>计划开始日期上限（含）。</summary>
    public DateTime? PlannedStartDateTo { get; set; }
}

/// <summary>
/// 领料确认请求体（API规范.md §8.3）。M3 只累加已领数量，库存扣减与流水记账归 M4（D-M3-4）。
/// </summary>
public class IssueWorkOrderDto
{
    /// <summary>本次领料条目，按物料维度累加。</summary>
    public List<IssueWorkOrderItemDto> Items { get; set; } = new();
}

/// <summary>单条领料条目：物料 + 本次领取数量 + 来源仓。</summary>
public class IssueWorkOrderItemDto
{
    /// <summary>物料 ID。</summary>
    public Guid MaterialId { get; set; }

    /// <summary>本次领取数量，必须大于 0 且不超过待领数量。</summary>
    public decimal IssuedQty { get; set; }

    /// <summary>
    /// 领料来源仓（D-M4-16 口径 C：入参优先，留空时回落到物料的默认仓
    /// <c>Material.DefaultWarehouseId</c>；两者皆空则拒绝领料）。
    /// </summary>
    public Guid? WarehouseId { get; set; }
}

/// <summary>
/// 完工入库请求体（D-M4-17 口径 A：入库仓与批次号由入参指定）。
/// 入库数量取工单实际产出 <c>ActualOutput</c>，产品物料取工单 <c>ProductMaterialId</c>。
/// </summary>
public class CompleteWorkOrderDto
{
    /// <summary>完工入库仓 ID，必填（库存账务需明确入账仓）。</summary>
    public Guid? WarehouseId { get; set; }

    /// <summary>生产批次号，可空，最长 32 字符。</summary>
    [StringLength(32)]
    public string? BatchNo { get; set; }

    /// <summary>单位成本，可空（本期不参与成本核算）。</summary>
    public decimal? UnitCost { get; set; }
}

/// <summary>
/// 报工请求体（需求文档 §12.2 / D-M3-6）。<c>stepId</c> 为空表示按工单整体报工；
/// 传入工序 ID 时必须是工单绑定路线下的工序。首次报工成功后工单自动由 <c>Released</c> 进入 <c>InProgress</c>。
/// </summary>
public class ReportWorkOrderDto
{
    /// <summary>工序 ID，可空。</summary>
    public Guid? StepId { get; set; }

    /// <summary>本次工时，不得为负。</summary>
    public decimal ActualHours { get; set; }

    /// <summary>合格数量，不得为负，计入工单实际产出。</summary>
    public decimal QualifiedQty { get; set; }

    /// <summary>不良数量，不得为负。</summary>
    public decimal DefectiveQty { get; set; }

    /// <summary>报废数量，不得为负且不得超过不良数量（D-M3-6）。</summary>
    public decimal ScrapQty { get; set; }

    /// <summary>报工人 ID，留空时取当前登录用户。</summary>
    public Guid? ReporterId { get; set; }

    /// <summary>报工时间，留空时取服务器当前时间。</summary>
    public DateTime? ReportTime { get; set; }
}
