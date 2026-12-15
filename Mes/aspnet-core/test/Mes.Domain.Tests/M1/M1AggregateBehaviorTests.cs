using System;
using System.Linq;
using Mes.Materials;
using Mes.ProcessRoutes;
using Mes.ProductionLines;
using Mes.Warehouses;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Mes.M1;

/// <summary>
/// M1-S2 领域层聚合行为与业务规则校验单测。
/// 仅覆盖聚合内部规则（不依赖数据库），跨聚合规则由领域服务的集成测试覆盖。
/// </summary>
public class M1AggregateBehaviorTests
{
    // ---------- 物料 ----------

    [Fact]
    public void Material_Code_Should_Be_Required()
    {
        var ex = Should.Throw<BusinessException>(() => new Material(Guid.NewGuid(), "  ", "螺栓", "个"));
        ex.Code.ShouldBe(MesDomainErrorCodes.Material.CodeRequired);
    }

    [Fact]
    public void Material_Code_Should_Not_Exceed_Max_Length()
    {
        var longCode = new string('A', Material.CodeMaxLength + 1);
        var ex = Should.Throw<BusinessException>(() => new Material(Guid.NewGuid(), longCode, "螺栓", "个"));
        ex.Code.ShouldBe(MesDomainErrorCodes.Material.CodeTooLong);
    }

    [Fact]
    public void Material_Code_Should_Be_Trimmed()
    {
        var material = new Material(Guid.NewGuid(), "  M-001  ", "螺栓", "个");
        material.Code.ShouldBe("M-001");
        material.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void Material_Name_And_Unit_Should_Be_Required()
    {
        Should.Throw<BusinessException>(() => new Material(Guid.NewGuid(), "M-001", " ", "个"))
            .Code.ShouldBe(MesDomainErrorCodes.Material.NameRequired);

        Should.Throw<BusinessException>(() => new Material(Guid.NewGuid(), "M-001", "螺栓", " "))
            .Code.ShouldBe(MesDomainErrorCodes.Material.UnitRequired);
    }

    [Fact]
    public void Material_SafetyStock_Should_Not_Be_Negative()
    {
        var material = new Material(Guid.NewGuid(), "M-001", "螺栓", "个");

        Should.Throw<BusinessException>(() => material.ChangeSafetyStock(-1m))
            .Code.ShouldBe(MesDomainErrorCodes.Material.SafetyStockNegative);

        material.ChangeSafetyStock(0m);
        material.SafetyStockQty.ShouldBe(0m);
    }

    [Fact]
    public void Material_Should_Support_Activate_And_Deactivate()
    {
        var material = new Material(Guid.NewGuid(), "M-001", "螺栓", "个");

        material.Deactivate();
        material.IsActive.ShouldBeFalse();

        material.Activate();
        material.IsActive.ShouldBeTrue();
    }

    // ---------- 仓库 ----------

    [Fact]
    public void Warehouse_Code_Should_Be_Required()
    {
        Should.Throw<BusinessException>(() => new Warehouse(Guid.NewGuid(), " ", "主仓"))
            .Code.ShouldBe(MesDomainErrorCodes.Warehouse.CodeRequired);
    }

    [Fact]
    public void Warehouse_Should_Reject_Self_As_Parent()
    {
        var warehouse = new Warehouse(Guid.NewGuid(), "WH-001", "主仓");

        Should.Throw<BusinessException>(() => warehouse.SetParent(warehouse.Id))
            .Code.ShouldBe(MesDomainErrorCodes.Warehouse.ParentSelfReference);
    }

    [Fact]
    public void Warehouse_Empty_Parent_Should_Mean_Root()
    {
        var warehouse = new Warehouse(Guid.NewGuid(), "WH-001", "主仓");

        warehouse.SetParent(Guid.Empty);
        warehouse.ParentId.ShouldBeNull();
    }

    // ---------- 产线 ----------

    [Fact]
    public void ProductionLine_Should_Require_Workshop()
    {
        Should.Throw<BusinessException>(() => new ProductionLine(Guid.NewGuid(), "线体1", Guid.Empty))
            .Code.ShouldBe(MesDomainErrorCodes.ProductionLine.WorkshopRequired);
    }

    [Fact]
    public void ProductionLine_Name_Should_Be_Required()
    {
        Should.Throw<BusinessException>(() => new ProductionLine(Guid.NewGuid(), " ", Guid.NewGuid()))
            .Code.ShouldBe(MesDomainErrorCodes.ProductionLine.NameRequired);
    }

    // ---------- 工艺路线 ----------

    [Fact]
    public void ProcessRoute_Should_Require_Product_Material()
    {
        Should.Throw<BusinessException>(() => new ProcessRoute(Guid.NewGuid(), Guid.Empty, "标准路线"))
            .Code.ShouldBe(MesDomainErrorCodes.ProcessRoute.ProductMaterialRequired);
    }

    [Fact]
    public void ProcessRoute_Name_Should_Be_Required()
    {
        Should.Throw<BusinessException>(() => new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), " "))
            .Code.ShouldBe(MesDomainErrorCodes.ProcessRoute.NameRequired);
    }

    [Fact]
    public void ProcessRoute_Should_Reject_Duplicated_Sequence()
    {
        var route = CreateRoute();
        route.AddStep(Guid.NewGuid(), 10, "下料");

        Should.Throw<BusinessException>(() => route.AddStep(Guid.NewGuid(), 10, "粗车"))
            .Code.ShouldBe(MesDomainErrorCodes.ProcessStep.SequenceDuplicated);
    }

    [Fact]
    public void ProcessRoute_Should_Reject_Non_Positive_Sequence()
    {
        var route = CreateRoute();

        Should.Throw<BusinessException>(() => route.AddStep(Guid.NewGuid(), 0, "下料"))
            .Code.ShouldBe(MesDomainErrorCodes.ProcessStep.SequenceInvalid);
    }

    [Fact]
    public void ProcessRoute_Should_Reject_Empty_Step_Name()
    {
        var route = CreateRoute();

        Should.Throw<BusinessException>(() => route.AddStep(Guid.NewGuid(), 10, " "))
            .Code.ShouldBe(MesDomainErrorCodes.ProcessStep.StepNameRequired);
    }

    [Fact]
    public void ProcessRoute_Should_Reject_Negative_Standard_Hours()
    {
        var route = CreateRoute();

        Should.Throw<BusinessException>(() => route.AddStep(Guid.NewGuid(), 10, "下料", -0.5m))
            .Code.ShouldBe(MesDomainErrorCodes.ProcessStep.StandardHoursNegative);
    }

    [Fact]
    public void ProcessRoute_Steps_Should_Be_Ordered_By_Sequence()
    {
        var route = CreateRoute();
        route.AddStep(Guid.NewGuid(), 30, "精车");
        route.AddStep(Guid.NewGuid(), 10, "下料");
        route.AddStep(Guid.NewGuid(), 20, "粗车");

        route.GetOrderedSteps().Select(s => s.SequenceNo).ShouldBe(new[] { 10, 20, 30 });
    }

    [Fact]
    public void ProcessRoute_Change_Sequence_Should_Keep_Unique()
    {
        var route = CreateRoute();
        var first = route.AddStep(Guid.NewGuid(), 10, "下料");
        route.AddStep(Guid.NewGuid(), 20, "粗车");

        Should.Throw<BusinessException>(() => route.ChangeStepSequence(first.Id, 20))
            .Code.ShouldBe(MesDomainErrorCodes.ProcessStep.SequenceDuplicated);

        route.ChangeStepSequence(first.Id, 30);
        first.SequenceNo.ShouldBe(30);
    }

    [Fact]
    public void ProcessRoute_Remove_Unknown_Step_Should_Throw_NotFound()
    {
        var route = CreateRoute();

        Should.Throw<BusinessException>(() => route.RemoveStep(Guid.NewGuid()))
            .Code.ShouldBe(MesDomainErrorCodes.ProcessStep.NotFound);
    }

    [Fact]
    public void ProcessRoute_Remove_Step_Should_Work()
    {
        var route = CreateRoute();
        var step = route.AddStep(Guid.NewGuid(), 10, "下料");

        route.RemoveStep(step.Id);
        route.Steps.ShouldBeEmpty();
    }

    private static ProcessRoute CreateRoute()
    {
        return new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "标准路线");
    }
}
