namespace Mes.WorkOrders;

/// <summary>
/// 工单状态（数据库设计.md §3.1 / API规范.md §8.1，对应 app_work_orders.status）。
/// 列类型 varchar(16)，存枚举名称。
/// 合法流转（M3-S0 冻结）：
/// Created→Released/Cancelled；Released→InProgress/Cancelled；
/// InProgress→Completed；Completed→Closed；Completed/Cancelled 为终态。
/// </summary>
public enum WorkOrderStatus
{
    /// <summary>已创建，未下达，可编辑计划。</summary>
    Created = 0,

    /// <summary>已下达，BOM 版本锁定，可开始领料。</summary>
    Released = 1,

    /// <summary>生产中，已有领料或报工记录。</summary>
    InProgress = 2,

    /// <summary>已完工，待归档。</summary>
    Completed = 3,

    /// <summary>已归档，终态。</summary>
    Closed = 4,

    /// <summary>已作废，终态。</summary>
    Cancelled = 5
}
