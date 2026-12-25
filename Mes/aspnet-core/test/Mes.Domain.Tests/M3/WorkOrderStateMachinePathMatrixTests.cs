using System;
using System.Collections.Generic;
using System.Linq;
using Mes.WorkOrders;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Mes.M3;

/// <summary>
/// M3-S6 状态机全路径测试（需求文档 §11.2，A8）。
/// 覆盖 6 个状态 × 6 个目标 = 36 组全路径矩阵，外加前置条件分支与终态封口，
/// 保证「合法流转全部放行、非法流转全部拒绝」不存在漏网组合。
/// </summary>
public class WorkOrderStateMachinePathMatrixTests
{
    private static readonly Guid Product = Guid.Parse("b1b2c3d4-0000-4000-8000-000000000101");
    private static readonly Guid BomHeader = Guid.Parse("b1b2c3d4-0000-4000-8000-000000000102");

    private static readonly WorkOrderStatus[] AllStates =
    {
        WorkOrderStatus.Created,
        WorkOrderStatus.Released,
        WorkOrderStatus.InProgress,
        WorkOrderStatus.Completed,
        WorkOrderStatus.Closed,
        WorkOrderStatus.Cancelled
    };

    /// <summary>合法流转期望矩阵（严格来自 §11.2 六条规则）。</summary>
    private static readonly HashSet<(WorkOrderStatus From, WorkOrderStatus To)> LegalPairs = new()
    {
        (WorkOrderStatus.Created, WorkOrderStatus.Released),
        (WorkOrderStatus.Created, WorkOrderStatus.Cancelled),
        (WorkOrderStatus.Released, WorkOrderStatus.InProgress),
        (WorkOrderStatus.Released, WorkOrderStatus.Cancelled),
        (WorkOrderStatus.InProgress, WorkOrderStatus.Completed),
        (WorkOrderStatus.Completed, WorkOrderStatus.Closed)
    };

    private static WorkOrder NewOrder()
    {
        return new WorkOrder(
            Guid.NewGuid(),
            "WO2026122200001",
            Product,
            BomHeader,
            100m,
            new DateTime(2026, 12, 22),
            new DateTime(2026, 12, 26));
    }

    private static WorkOrder AddReport(WorkOrder order)
    {
        order.AddReport(
            Guid.NewGuid(),
            stepId: null,
            actualHours: 4m,
            qualifiedQty: 20m,
            defectiveQty: 0m,
            scrapQty: 0m,
            reporterId: null,
            reportTime: new DateTime(2026, 12, 22, 9, 0, 0));
        return order;
    }

    /// <summary>构造处于指定状态的工单（沿合法主链推进，报工前置条件一并满足）。</summary>
    private static WorkOrder OrderInState(WorkOrderStatus target)
    {
        var order = NewOrder();

        if (target == WorkOrderStatus.Created)
        {
            return order;
        }

        if (target == WorkOrderStatus.Cancelled)
        {
            WorkOrderStateMachine.Transit(order, WorkOrderStatus.Cancelled);
            return order;
        }

        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Released);

        if (target == WorkOrderStatus.Released)
        {
            return order;
        }

        AddReport(order);
        WorkOrderStateMachine.Transit(order, WorkOrderStatus.InProgress);

        if (target == WorkOrderStatus.InProgress)
        {
            return order;
        }

        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Completed);

        if (target == WorkOrderStatus.Completed)
        {
            return order;
        }

        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Closed);
        return order;
    }

    public static IEnumerable<object[]> AllPathPairs()
    {
        foreach (var from in AllStates)
        {
            foreach (var to in AllStates)
            {
                yield return new object[] { from, to, LegalPairs.Contains((from, to)) };
            }
        }
    }

    // ---------- 全路径矩阵：36 组逐一判定 ----------

    [Theory]
    [MemberData(nameof(AllPathPairs))]
    public void Every_State_Pair_Should_Match_Legal_Matrix(
        WorkOrderStatus from,
        WorkOrderStatus to,
        bool expectedLegal)
    {
        WorkOrderStateMachine.CanTransit(from, to).ShouldBe(expectedLegal);

        var order = OrderInState(from);
        order.Status.ShouldBe(from);

        if (expectedLegal)
        {
            // Released → InProgress 的前置条件是「已有报工」（§11.2），补齐后验证可达性
            if (from == WorkOrderStatus.Released && to == WorkOrderStatus.InProgress)
            {
                AddReport(order);
            }

            WorkOrderStateMachine.CanTransit(order, to).ShouldBeTrue();
            WorkOrderStateMachine.Transit(order, to);
            order.Status.ShouldBe(to);
        }
        else
        {
            WorkOrderStateMachine.CanTransit(order, to).ShouldBeFalse();

            var ex = Should.Throw<BusinessException>(() => WorkOrderStateMachine.Transit(order, to));
            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.InvalidStateTransition);
            ex.Data["fromState"].ShouldBe(from.ToString());
            ex.Data["toState"].ShouldBe(to.ToString());
            ex.Data["currentStatus"].ShouldBe(from.ToString());
            order.Status.ShouldBe(from);
        }
    }

    // ---------- 允许目标集合与矩阵一致 ----------

    [Theory]
    [InlineData(WorkOrderStatus.Created)]
    [InlineData(WorkOrderStatus.Released)]
    [InlineData(WorkOrderStatus.InProgress)]
    [InlineData(WorkOrderStatus.Completed)]
    [InlineData(WorkOrderStatus.Closed)]
    [InlineData(WorkOrderStatus.Cancelled)]
    public void AllowedTargets_Should_Match_Legal_Matrix(WorkOrderStatus from)
    {
        var expected = LegalPairs.Where(p => p.From == from).Select(p => p.To).OrderBy(x => x).ToArray();
        var actual = WorkOrderStateMachine.GetAllowedTargets(from).OrderBy(x => x).ToArray();

        actual.ShouldBe(expected);
    }

    // ---------- 前置条件分支 ----------

    [Fact]
    public void Released_To_InProgress_Should_Be_Rejected_Without_Report()
    {
        var order = OrderInState(WorkOrderStatus.Released);

        WorkOrderStateMachine.CanTransit(order, WorkOrderStatus.InProgress).ShouldBeFalse();

        var ex = Should.Throw<BusinessException>(() =>
            WorkOrderStateMachine.Transit(order, WorkOrderStatus.InProgress));
        ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.InvalidStateTransition);
        ex.Data["fromState"].ShouldBe(nameof(WorkOrderStatus.Released));
        ex.Data["toState"].ShouldBe(nameof(WorkOrderStatus.InProgress));
        order.Status.ShouldBe(WorkOrderStatus.Released);
    }

    [Fact]
    public void Released_To_InProgress_Should_Pass_Once_Reported()
    {
        var order = OrderInState(WorkOrderStatus.Released);
        AddReport(order);

        WorkOrderStateMachine.CanTransit(order, WorkOrderStatus.InProgress).ShouldBeTrue();
        WorkOrderStateMachine.Transit(order, WorkOrderStatus.InProgress);
        order.Status.ShouldBe(WorkOrderStatus.InProgress);
    }

    [Fact]
    public void Released_To_Cancelled_Should_Be_Rejected_When_Reported()
    {
        var order = OrderInState(WorkOrderStatus.Released);
        AddReport(order);

        WorkOrderStateMachine.CanTransit(order, WorkOrderStatus.Cancelled).ShouldBeFalse();

        var ex = Should.Throw<BusinessException>(() =>
            WorkOrderStateMachine.Transit(order, WorkOrderStatus.Cancelled));
        ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.InvalidStateTransition);
        order.Status.ShouldBe(WorkOrderStatus.Released);
    }

    [Fact]
    public void Released_To_Cancelled_Should_Pass_Without_Report()
    {
        var order = OrderInState(WorkOrderStatus.Released);

        WorkOrderStateMachine.CanTransit(order, WorkOrderStatus.Cancelled).ShouldBeTrue();
        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Cancelled);
        order.Status.ShouldBe(WorkOrderStatus.Cancelled);
    }

    // ---------- 终态封口 ----------

    [Theory]
    [InlineData(WorkOrderStatus.Cancelled)]
    [InlineData(WorkOrderStatus.Closed)]
    public void Terminal_States_Should_Seal_All_Outbound(WorkOrderStatus terminal)
    {
        WorkOrderStateMachine.IsTerminal(terminal).ShouldBeTrue();
        WorkOrderStateMachine.GetAllowedTargets(terminal).ShouldBeEmpty();

        var order = OrderInState(terminal);
        order.Status.ShouldBe(terminal);

        foreach (var to in AllStates)
        {
            WorkOrderStateMachine.CanTransit(order, to).ShouldBeFalse();
            var ex = Should.Throw<BusinessException>(() => WorkOrderStateMachine.Transit(order, to));
            ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.InvalidStateTransition);
            ex.Data["allowedTargets"]!.ToString().ShouldBeEmpty();
            order.Status.ShouldBe(terminal);
        }
    }

    [Theory]
    [InlineData(WorkOrderStatus.Created)]
    [InlineData(WorkOrderStatus.Released)]
    [InlineData(WorkOrderStatus.InProgress)]
    [InlineData(WorkOrderStatus.Completed)]
    public void Non_Terminal_States_Should_Not_Be_Sealed(WorkOrderStatus state)
    {
        WorkOrderStateMachine.IsTerminal(state).ShouldBeFalse();
        WorkOrderStateMachine.GetAllowedTargets(state).ShouldNotBeEmpty();
    }
}
