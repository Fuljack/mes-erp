using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.WorkOrders;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Mes.M3;

/// <summary>
/// M3-S2 领域层单测：工单状态机（T-WO-02 / T-WO-03 / T-WO-04，L1）。
/// 全部基于内存聚合，不依赖数据库；断言统一使用 BusinessException.Code（A8 判定项）。
/// </summary>
public class WorkOrderStateMachineTests
{
    private static readonly Guid Product = Guid.Parse("b1b2c3d4-0000-4000-8000-000000000001");
    private static readonly Guid BomHeader = Guid.Parse("b1b2c3d4-0000-4000-8000-000000000002");

    private static WorkOrder NewOrder()
    {
        return new WorkOrder(
            Guid.NewGuid(),
            "WO2026122100001",
            Product,
            BomHeader,
            100m,
            new DateTime(2026, 12, 21),
            new DateTime(2026, 12, 25));
    }

    private static WorkOrder WithReport(WorkOrder order)
    {
        order.AddReport(
            Guid.NewGuid(),
            stepId: null,
            actualHours: 8m,
            qualifiedQty: 100m,
            defectiveQty: 0m,
            scrapQty: 0m,
            reporterId: null,
            reportTime: new DateTime(2026, 12, 21, 9, 0, 0));
        return order;
    }

    // ---------- T-WO-02：Created 直接跳 Completed ----------

    [Fact]
    public void Created_Should_Not_Transit_Directly_To_Completed()
    {
        var order = NewOrder();

        WorkOrderStateMachine.CanTransit(order.Status, WorkOrderStatus.Completed).ShouldBeFalse();

        var ex = Should.Throw<BusinessException>(() =>
            WorkOrderStateMachine.Transit(order, WorkOrderStatus.Completed));

        ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.InvalidStateTransition);
        ex.Data["fromState"].ShouldBe(nameof(WorkOrderStatus.Created));
        ex.Data["toState"].ShouldBe(nameof(WorkOrderStatus.Completed));
        order.Status.ShouldBe(WorkOrderStatus.Created);
    }

    // ---------- T-WO-03：Released 跳 Closed ----------

    [Fact]
    public void Released_Should_Not_Transit_To_Closed()
    {
        var order = NewOrder();
        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Released);

        var ex = Should.Throw<BusinessException>(() =>
            WorkOrderStateMachine.Transit(order, WorkOrderStatus.Closed));

        ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.InvalidStateTransition);
        ex.Data["allowedTargets"].ShouldBe("InProgress,Cancelled");
        order.Status.ShouldBe(WorkOrderStatus.Released);
    }

    // ---------- T-WO-04：Completed 后执行取消 ----------

    [Fact]
    public void Completed_Should_Not_Be_Cancelled_And_Must_Go_Closed()
    {
        var order = WithReport(NewOrder());
        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Released);
        WorkOrderStateMachine.Transit(order, WorkOrderStatus.InProgress);
        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Completed);

        var ex = Should.Throw<BusinessException>(() =>
            WorkOrderStateMachine.Transit(order, WorkOrderStatus.Cancelled));

        ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.InvalidStateTransition);
        var hint = ex.Data["hint"] as string;
        hint.ShouldNotBeNullOrEmpty();
        hint!.ShouldContain("Reversal");
        order.Status.ShouldBe(WorkOrderStatus.Completed);

        // Completed 的唯一合法出口是归档 Closed。
        WorkOrderStateMachine.GetAllowedTargets(WorkOrderStatus.Completed)
            .ShouldBe(new[] { WorkOrderStatus.Closed });
        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Closed);
        order.Status.ShouldBe(WorkOrderStatus.Closed);
    }

    // ---------- 主链路与终态（A7） ----------

    [Fact]
    public void MainChain_Should_Go_Through_To_Closed()
    {
        var order = NewOrder();

        WorkOrderStateMachine.CanTransit(WorkOrderStatus.Created, WorkOrderStatus.Released).ShouldBeTrue();
        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Released);

        // Released → InProgress 需先有报工（A9 首次报工自动开工）。
        WorkOrderStateMachine.CanTransit(order, WorkOrderStatus.InProgress).ShouldBeFalse();
        WithReport(order);
        WorkOrderStateMachine.Transit(order, WorkOrderStatus.InProgress);

        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Completed);
        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Closed);

        order.Status.ShouldBe(WorkOrderStatus.Closed);
        WorkOrderStateMachine.IsTerminal(WorkOrderStatus.Closed).ShouldBeTrue();
        WorkOrderStateMachine.IsTerminal(WorkOrderStatus.Cancelled).ShouldBeTrue();
        WorkOrderStateMachine.IsTerminal(WorkOrderStatus.Completed).ShouldBeFalse();
    }

    // ---------- 规则表完整性：11 条用例覆盖的状态组合 ----------

    [Fact]
    public void ValidTransitions_Should_Match_Six_Rules()
    {
        var valid = new List<(WorkOrderStatus From, WorkOrderStatus To)>();
        foreach (var from in Enum.GetValues<WorkOrderStatus>())
        {
            foreach (var to in Enum.GetValues<WorkOrderStatus>())
            {
                if (WorkOrderStateMachine.CanTransit(from, to))
                {
                    valid.Add((from, to));
                }
            }
        }

        valid.Count.ShouldBe(6);
        valid.ShouldContain((WorkOrderStatus.Created, WorkOrderStatus.Released));
        valid.ShouldContain((WorkOrderStatus.Created, WorkOrderStatus.Cancelled));
        valid.ShouldContain((WorkOrderStatus.Released, WorkOrderStatus.InProgress));
        valid.ShouldContain((WorkOrderStatus.Released, WorkOrderStatus.Cancelled));
        valid.ShouldContain((WorkOrderStatus.InProgress, WorkOrderStatus.Completed));
        valid.ShouldContain((WorkOrderStatus.Completed, WorkOrderStatus.Closed));

        // 已完成报工的 Released 工单允许作废；已报工后不允许再直接取消（需走状态机规则）。
        var reported = WithReport(NewOrder());
        WorkOrderStateMachine.Transit(reported, WorkOrderStatus.Released);
        WorkOrderStateMachine.CanTransit(reported, WorkOrderStatus.Cancelled).ShouldBeFalse();
    }

    [Fact]
    public void AllRules_Should_Declare_FromAndToState()
    {
        WorkOrderStateMachine.Rules.Count.ShouldBe(6);
        foreach (var rule in WorkOrderStateMachine.Rules)
        {
            rule.FromState.ShouldNotBe(rule.ToState);
            rule.Description.ShouldNotBeNullOrWhiteSpace();
        }
    }

    // ---------- T-DOC-04 前置：工单号不可变（A3） ----------

    [Fact]
    public void OrderNo_Should_Be_Immutable()
    {
        var order = NewOrder();

        // 幂等设置同值不报错
        order.ChangeOrderNo("WO2026122100001");
        order.OrderNo.ShouldBe("WO2026122100001");

        var ex = Should.Throw<BusinessException>(() => order.ChangeOrderNo("WO2026122100002"));
        ex.Code.ShouldBe(MesDomainErrorCodes.WorkOrder.OrderNoImmutable);
        order.OrderNo.ShouldBe("WO2026122100001");
    }
}
