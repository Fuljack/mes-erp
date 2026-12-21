using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;

namespace Mes.WorkOrders;

/// <summary>
/// 单条工单流转规则（需求文档 §11.2 口径：FromState / ToState / ConditionFunc）。
/// <see cref="ConditionFunc"/> 为空表示该流转无附加前置条件，仅受状态可达性约束。
/// </summary>
public sealed class WorkOrderTransitionRule
{
    public WorkOrderTransitionRule(
        WorkOrderStatus fromState,
        WorkOrderStatus toState,
        Func<WorkOrder, bool>? conditionFunc = null,
        string? description = null)
    {
        FromState = fromState;
        ToState = toState;
        ConditionFunc = conditionFunc;
        Description = description ?? $"{fromState} -> {toState}";
    }

    /// <summary>流转起点状态。</summary>
    public WorkOrderStatus FromState { get; }

    /// <summary>流转目标状态。</summary>
    public WorkOrderStatus ToState { get; }

    /// <summary>前置条件检查，返回 false 时该流转不可执行；为空视为无条件。</summary>
    public Func<WorkOrder, bool>? ConditionFunc { get; }

    /// <summary>规则说明，便于日志与错误提示。</summary>
    public string Description { get; }

    /// <summary>判定当前工单是否满足该规则的前置条件（不校验状态可达性）。</summary>
    public bool IsSatisfied(WorkOrder order)
    {
        Check.NotNull(order, nameof(order));
        return ConditionFunc == null || ConditionFunc(order);
    }
}

/// <summary>
/// 工单状态机（M3-S2，需求文档 §11.2）。合法流转集中声明为 <see cref="Rules"/>，
/// 所有状态变更入口统一经 <see cref="EnsureCanTransit"/> / <see cref="Transit"/> 校验，
/// 非法流转抛 <see cref="MesDomainErrorCodes.WorkOrder.InvalidStateTransition"/>（A8）。
/// 完整主链路：Created -> Released -> InProgress -> Completed -> Closed；
/// Cancelled 只能从 Created / Released 进入，Completed 后的反向调整走冲销（Reversal）而非取消。
/// </summary>
public static class WorkOrderStateMachine
{
    private static readonly IReadOnlyList<WorkOrderTransitionRule> _rules = new List<WorkOrderTransitionRule>
    {
        new(
            WorkOrderStatus.Created,
            WorkOrderStatus.Released,
            description: "下达：Created -> Released"),
        new(
            WorkOrderStatus.Created,
            WorkOrderStatus.Cancelled,
            description: "未下达直接作废：Created -> Cancelled"),
        new(
            WorkOrderStatus.Released,
            WorkOrderStatus.InProgress,
            order => order.Reports.Count > 0,
            "开工：首次报工后自动进入 InProgress，Released -> InProgress"),
        new(
            WorkOrderStatus.Released,
            WorkOrderStatus.Cancelled,
            order => order.Reports.Count == 0,
            "已下达未开工可作废：Released -> Cancelled"),
        new(
            WorkOrderStatus.InProgress,
            WorkOrderStatus.Completed,
            order => order.Reports.Count > 0,
            "完工：需至少一条报工，产出/领料/工序前置由 WorkOrderManager 校验，InProgress -> Completed"),
        new(
            WorkOrderStatus.Completed,
            WorkOrderStatus.Closed,
            description: "归档：Completed -> Closed"),
    };

    /// <summary>全部合法流转规则（只读，顺序稳定）。</summary>
    public static IReadOnlyList<WorkOrderTransitionRule> Rules => _rules;

    /// <summary>终态集合：Completed 之后只能归档，Cancelled / Closed 不再流转。</summary>
    public static IReadOnlyCollection<WorkOrderStatus> TerminalStates { get; } = new[]
    {
        WorkOrderStatus.Cancelled,
        WorkOrderStatus.Closed,
    };

    /// <summary>查询指定状态可达的目标状态集合（供 UI 按钮渲染与校验共用）。</summary>
    public static IReadOnlyCollection<WorkOrderStatus> GetAllowedTargets(WorkOrderStatus fromState)
    {
        return _rules.Where(r => r.FromState == fromState).Select(r => r.ToState).ToList();
    }

    /// <summary>按状态对查找规则，不存在返回 null。</summary>
    public static WorkOrderTransitionRule? FindRule(WorkOrderStatus fromState, WorkOrderStatus toState)
    {
        return _rules.FirstOrDefault(r => r.FromState == fromState && r.ToState == toState);
    }

    /// <summary>判断流转是否合法（仅看状态可达性，不看前置条件）。</summary>
    public static bool CanTransit(WorkOrderStatus fromState, WorkOrderStatus toState)
    {
        return FindRule(fromState, toState) != null;
    }

    /// <summary>判断流转是否可执行（状态可达 + 前置条件满足）。</summary>
    public static bool CanTransit(WorkOrder order, WorkOrderStatus toState)
    {
        Check.NotNull(order, nameof(order));
        var rule = FindRule(order.Status, toState);
        return rule != null && rule.IsSatisfied(order);
    }

    /// <summary>
    /// 校验流转合法性：非法流转抛 <see cref="MesDomainErrorCodes.WorkOrder.InvalidStateTransition"/>，
    /// 数据里带当前状态、目标状态与允许的目标集合，便于前端提示（A8）。
    /// </summary>
    public static void EnsureCanTransit(WorkOrder order, WorkOrderStatus toState)
    {
        Check.NotNull(order, nameof(order));

        var rule = FindRule(order.Status, toState);
        if (rule == null)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.InvalidStateTransition)
                .WithData("workOrderId", order.Id)
                .WithData("currentStatus", order.Status.ToString())
                .WithData("targetStatus", toState.ToString())
                .WithData("fromState", order.Status.ToString())
                .WithData("toState", toState.ToString())
                .WithData("allowedTargets", string.Join(",", GetAllowedTargets(order.Status)))
                .WithData("hint", BuildHint(order.Status, toState));
        }

        if (!rule.IsSatisfied(order))
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.InvalidStateTransition)
                .WithData("workOrderId", order.Id)
                .WithData("currentStatus", order.Status.ToString())
                .WithData("targetStatus", toState.ToString())
                .WithData("fromState", order.Status.ToString())
                .WithData("toState", toState.ToString())
                .WithData("rule", rule.Description)
                .WithData("hint", $"流转 {rule.Description} 的前置条件未满足");
        }
    }

    /// <summary>校验并执行流转：合法则写入目标状态，非法直接抛出。</summary>
    public static void Transit(WorkOrder order, WorkOrderStatus toState)
    {
        EnsureCanTransit(order, toState);
        order.SetStatus(toState);
    }

    /// <summary>状态是否终态（Closed / Cancelled）。</summary>
    public static bool IsTerminal(WorkOrderStatus status)
    {
        return TerminalStates.Contains(status);
    }

    private static string BuildHint(WorkOrderStatus fromState, WorkOrderStatus toState)
    {
        if (fromState == WorkOrderStatus.Completed && toState == WorkOrderStatus.Cancelled)
        {
            return "Completed 工单不可取消，只能归档为 Closed；数量/物料差异请走冲销（Reversal）反向单据";
        }

        if (IsTerminal(fromState))
        {
            return $"{fromState} 为终态，不可再流转";
        }

        var allowed = GetAllowedTargets(fromState);
        return allowed.Count == 0
            ? $"{fromState} 无任何合法流转"
            : $"{fromState} 只允许流转至 {string.Join("/", allowed)}";
    }
}
