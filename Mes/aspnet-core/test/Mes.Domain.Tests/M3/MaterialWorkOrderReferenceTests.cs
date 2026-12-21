using System;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.M1;
using Mes.Materials;
using Mes.ProcessRoutes;
using Mes.Warehouses;
using Mes.WorkOrders;
using NSubstitute;
using Shouldly;
using Xunit;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace Mes.M3;

/// <summary>
/// M3-S2 回补用例：删除物料的引用校验需覆盖工单（回归 1.1.10）。
/// 覆盖「作为工单产品被引用」「作为工单领料明细物料被引用」两个分支，以及无工单引用不拦截的基线。
/// 仓储以替身承载，只验证领域分支判定与错误码；SQL 翻译由 EFCore 层集成用例承载。
/// </summary>
public class MaterialWorkOrderReferenceTests
{
    private readonly IRepository<Material, Guid> _materialRepository;
    private readonly IRepository<Warehouse, Guid> _warehouseRepository;
    private readonly IRepository<ProcessRoute, Guid> _processRouteRepository;
    private readonly IRepository<BomHeader, Guid> _bomHeaderRepository;
    private readonly IRepository<WorkOrder, Guid> _workOrderRepository;

    public MaterialWorkOrderReferenceTests()
    {
        _materialRepository = Substitute.For<IRepository<Material, Guid>>();
        _warehouseRepository = Substitute.For<IRepository<Warehouse, Guid>>();
        _processRouteRepository = Substitute.For<IRepository<ProcessRoute, Guid>>();
        _bomHeaderRepository = Substitute.For<IRepository<BomHeader, Guid>>();
        _workOrderRepository = Substitute.For<IRepository<WorkOrder, Guid>>();
    }

    /// <summary>T-MAT-INUSE-WO-01：物料作为工单产品被引用时，删除必须拦截。</summary>
    [Fact]
    public async Task EnsureCanBeDeleted_Should_Throw_InUse_When_Referenced_As_WorkOrder_Product()
    {
        var material = NewMaterial("M3-MAT-WO-P");
        StubWorkOrderFound();

        var manager = CreateManager();

        var ex = await Should.ThrowAsync<BusinessException>(() => manager.EnsureCanBeDeletedAsync(material));
        ex.Code.ShouldBe(MesDomainErrorCodes.Material.InUse);
        ex.Data["code"].ShouldBe(material.Code);
        ex.Data["referencedBy"].ShouldBe("WorkOrder.ProductMaterialId");
    }

    /// <summary>T-MAT-INUSE-WO-02：工单领料明细引用该物料时，删除必须拦截。</summary>
    [Fact]
    public async Task EnsureCanBeDeleted_Should_Throw_InUse_When_Referenced_As_WorkOrder_Material()
    {
        var material = NewMaterial("M3-MAT-WO-M");
        _workOrderRepository
            .FindAsync(Arg.Any<Expression<Func<WorkOrder, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<WorkOrder?>(null), Task.FromResult<WorkOrder?>(NewWorkOrder()));

        var manager = CreateManager();

        var ex = await Should.ThrowAsync<BusinessException>(() => manager.EnsureCanBeDeletedAsync(material));
        ex.Code.ShouldBe(MesDomainErrorCodes.Material.InUse);
        ex.Data["referencedBy"].ShouldBe("WorkOrderMaterial.MaterialId");
    }

    /// <summary>基线：无任何工单引用时不应拦截。</summary>
    [Fact]
    public async Task EnsureCanBeDeleted_Should_Pass_When_No_WorkOrder_References()
    {
        var material = NewMaterial("M3-MAT-WO-FREE");
        var manager = CreateManager();

        await Should.NotThrowAsync(() => manager.EnsureCanBeDeletedAsync(material));
    }

    private void StubWorkOrderFound()
        => _workOrderRepository
            .FindAsync(Arg.Any<Expression<Func<WorkOrder, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<WorkOrder?>(NewWorkOrder()));

    private MaterialManager CreateManager()
        => new(_materialRepository, _warehouseRepository, _processRouteRepository, _bomHeaderRepository, _workOrderRepository)
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };

    private static Material NewMaterial(string code) => new(Guid.NewGuid(), code, "被测物料", "件");

    private static WorkOrder NewWorkOrder()
        => new(
            Guid.NewGuid(),
            "WO2026122100001",
            Guid.NewGuid(),
            Guid.NewGuid(),
            100m,
            new DateTime(2026, 12, 21),
            new DateTime(2026, 12, 25));
}
