using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.Materials;
using Mes.ProcessRoutes;
using Mes.ProductionLines;
using Mes.Warehouses;
using Mes.WorkOrders;
using Mes.Workshops;
using NSubstitute;
using Shouldly;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Mes.M1;

/// <summary>
/// M1-S2 领域服务单元测试。
/// 覆盖聚合内部规则之外的跨聚合业务规则：物料编码租户内唯一、工艺路线必须绑定存在的产品物料、
/// 被工艺路线引用的物料不可删除、产线必须归属存在的车间。
/// 仓储用 NSubstitute 替身，替身按传入谓词对内存集合真实过滤（而非返回固定值），
/// 从而能对"条件写错/漏写"的生产代码破坏产生红灯；不依赖数据库，断言统一使用 BusinessException.Code。
/// </summary>
public class M1DomainServiceTests
{
    private readonly IRepository<Material, Guid> _materialRepository = Substitute.For<IRepository<Material, Guid>>();
    private readonly IRepository<Warehouse, Guid> _warehouseRepository = Substitute.For<IRepository<Warehouse, Guid>>();
    private readonly IRepository<Workshop, Guid> _workshopRepository = Substitute.For<IRepository<Workshop, Guid>>();
    private readonly IRepository<ProductionLine, Guid> _productionLineRepository = Substitute.For<IRepository<ProductionLine, Guid>>();
    private readonly IRepository<ProcessRoute, Guid> _processRouteRepository = Substitute.For<IRepository<ProcessRoute, Guid>>();

    // ---------- 规则 1：物料编码租户内唯一 ----------

    [Fact]
    public async Task Material_CreateAsync_Should_Throw_CodeDuplicated_When_Code_Exists()
    {
        SetupFind(_materialRepository, new[] { new Material(Guid.NewGuid(), "M-001", "螺栓", "个") });
        var manager = CreateMaterialManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CreateAsync("M-001", "螺母", "个"));

        ex.Code.ShouldBe(MesDomainErrorCodes.Material.CodeDuplicated);
        await _materialRepository.DidNotReceive()
            .InsertAsync(Arg.Any<Material>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Material_CreateAsync_Should_Create_When_Code_Not_Exists()
    {
        SetupFind(_materialRepository, new[] { new Material(Guid.NewGuid(), "M-009", "螺栓", "个") });
        SetupInsert(_materialRepository);
        var manager = CreateMaterialManager();

        var material = await manager.CreateAsync("M-002", "螺母", "个");

        material.Code.ShouldBe("M-002");
        material.Name.ShouldBe("螺母");
        material.Unit.ShouldBe("个");
        material.Id.ShouldNotBe(Guid.Empty);
    }

    // ---------- 规则 2：工艺路线必须绑定存在的产品物料 ----------

    [Fact]
    public async Task ProcessRoute_CreateAsync_Should_Throw_ProductMaterialRequired_When_ProductMaterialId_Empty()
    {
        SetupFind(_materialRepository, new[] { new Material(Guid.NewGuid(), "M-010", "螺栓", "个") });
        var manager = CreateProcessRouteManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CreateAsync(Guid.Empty, "默认工艺路线"));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProcessRoute.ProductMaterialRequired);
    }

    [Fact]
    public async Task ProcessRoute_CreateAsync_Should_Throw_ProductMaterialNotFound_When_Material_Not_Exists()
    {
        SetupFind(_materialRepository, new[] { new Material(Guid.NewGuid(), "M-011", "螺栓", "个") });
        SetupFind(_processRouteRepository, Array.Empty<ProcessRoute>());
        var manager = CreateProcessRouteManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CreateAsync(Guid.NewGuid(), "默认工艺路线"));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProcessRoute.ProductMaterialNotFound);
    }

    [Fact]
    public async Task ProcessRoute_CreateAsync_Should_Create_When_ProductMaterial_Exists()
    {
        var product = new Material(Guid.NewGuid(), "M-003", "成品", "台");
        SetupFind(_materialRepository, new[] { new Material(Guid.NewGuid(), "M-012", "螺栓", "个"), product });
        SetupFind(_processRouteRepository, new[] { new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "其他产品路线") });
        SetupInsert(_processRouteRepository);
        var manager = CreateProcessRouteManager();

        var route = await manager.CreateAsync(product.Id, "成品装配路线");

        route.ProductMaterialId.ShouldBe(product.Id);
        route.Name.ShouldBe("成品装配路线");
    }

    // ---------- 规则 3：被工艺路线引用的物料不可删除 ----------

    [Fact]
    public async Task Material_EnsureCanBeDeletedAsync_Should_Throw_InUse_When_Referenced_By_ProcessRoute()
    {
        var material = new Material(Guid.NewGuid(), "M-004", "半成品", "件");
        SetupFind(_processRouteRepository, new[]
        {
            new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "其他产品路线"),
            new ProcessRoute(Guid.NewGuid(), material.Id, "半成品工艺路线")
        });
        var manager = CreateMaterialManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.EnsureCanBeDeletedAsync(material));

        ex.Code.ShouldBe(MesDomainErrorCodes.Material.InUse);
    }

    [Fact]
    public async Task Material_EnsureCanBeDeletedAsync_Should_Pass_When_Not_Referenced()
    {
        var material = new Material(Guid.NewGuid(), "M-005", "未引用物料", "件");
        SetupFind(_processRouteRepository, new[]
        {
            new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "其他产品路线")
        });
        var manager = CreateMaterialManager();

        await Should.NotThrowAsync(async () => await manager.EnsureCanBeDeletedAsync(material));
    }

    // ---------- 规则 3：产线必须归属存在的车间 ----------

    [Fact]
    public async Task ProductionLine_CreateAsync_Should_Throw_WorkshopRequired_When_WorkshopId_Empty()
    {
        SetupFind(_workshopRepository, new[] { new Workshop(Guid.NewGuid(), "装配车间") });
        var manager = CreateProductionLineManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CreateAsync("一号产线", Guid.Empty));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProductionLine.WorkshopRequired);
    }

    [Fact]
    public async Task ProductionLine_CreateAsync_Should_Throw_WorkshopNotFound_When_Workshop_Not_Exists()
    {
        SetupFind(_workshopRepository, new[] { new Workshop(Guid.NewGuid(), "装配车间") });
        SetupFind(_productionLineRepository, Array.Empty<ProductionLine>());
        var manager = CreateProductionLineManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CreateAsync("一号产线", Guid.NewGuid()));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProductionLine.WorkshopNotFound);
    }

    [Fact]
    public async Task ProductionLine_CreateAsync_Should_Create_When_Workshop_Exists()
    {
        var workshop = new Workshop(Guid.NewGuid(), "装配车间");
        SetupFind(_workshopRepository, new[] { new Workshop(Guid.NewGuid(), "机加车间"), workshop });
        SetupFind(_productionLineRepository, Array.Empty<ProductionLine>());
        SetupInsert(_productionLineRepository);
        var manager = CreateProductionLineManager();

        var line = await manager.CreateAsync("一号产线", workshop.Id);

        line.Name.ShouldBe("一号产线");
        line.WorkshopId.ShouldBe(workshop.Id);
    }

    // ---------- 规则 5：工序序号（M1-S4 裁定 D15）----------
    // 客户端可指定 sequenceNo；未指定时取当前最大序号 +1（空路线从 1 开始）；
    // 与既有工序序号冲突抛 Mes:ProcessStep:SequenceDuplicated。

    [Fact]
    public void ProcessRoute_AddStep_Should_Use_Client_SequenceNo_When_Provided()
    {
        var route = new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "产品A路线");
        var manager = CreateProcessRouteManager();
        manager.AddStep(route, "下料", 0.5m, 10);
        manager.AddStep(route, "粗车", 1.5m, 20);

        var step = manager.AddStep(route, "精车", 2m, 5);

        step.SequenceNo.ShouldBe(5);
        step.StepName.ShouldBe("精车");
        route.GetOrderedSteps().Select(s => s.SequenceNo).ShouldBe(new[] { 5, 10, 20 });
    }

    [Fact]
    public void ProcessRoute_AddStep_Should_Generate_Next_SequenceNo_When_Not_Provided()
    {
        var manager = CreateProcessRouteManager();
        var route = new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "产品B路线");

        var firstOnEmptyRoute = manager.AddStep(route, "下料", 0.5m);
        manager.AddStep(route, "粗车", 1m, 7);
        var appended = manager.AddStep(route, "精车", 1m);

        firstOnEmptyRoute.SequenceNo.ShouldBe(1);
        appended.SequenceNo.ShouldBe(8);
    }

    [Fact]
    public void ProcessRoute_AddStep_Should_Throw_SequenceDuplicated_When_Client_SequenceNo_Conflicts()
    {
        var route = new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "产品C路线");
        var manager = CreateProcessRouteManager();
        manager.AddStep(route, "下料", 0.5m, 10);

        var ex = Should.Throw<BusinessException>(() => manager.AddStep(route, "粗车", 1m, 10));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProcessStep.SequenceDuplicated);
        route.GetOrderedSteps().Count.ShouldBe(1);
    }

    // ---------- 规则 6：删除引用校验钩子（M1-S4 裁定 D11）----------
    // M1 阶段工艺路线/产线均无对外引用（工单表属 M3 未落地），钩子应放行；
    // 方法体已留 TODO(D11) 供 M3 回补工单引用校验。

    [Fact]
    public async Task ProcessRoute_EnsureCanBeDeletedAsync_Should_Pass_In_M1()
    {
        var route = new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "待删路线");
        var manager = CreateProcessRouteManager();

        await Should.NotThrowAsync(async () => await manager.EnsureCanBeDeletedAsync(route));
    }

    [Fact]
    public async Task ProductionLine_EnsureCanBeDeletedAsync_Should_Pass_In_M1()
    {
        var line = new ProductionLine(Guid.NewGuid(), "待删产线", Guid.NewGuid());
        var manager = CreateProductionLineManager();

        await Should.NotThrowAsync(async () => await manager.EnsureCanBeDeletedAsync(line));
    }

    // ---------- 仓储替身：按谓词对内存集合真实过滤 ----------

    /// <summary>
    /// 让仓储替身模拟真实仓储语义：对内存集合适用生产代码传入的谓词。
    /// 这样一旦生产代码的过滤条件被改写（恒真/恒假/漏判字段），用例即可变红。
    /// </summary>
    private static void SetupFind<TEntity>(IRepository<TEntity, Guid> repository, IReadOnlyCollection<TEntity> source)
        where TEntity : class, IEntity<Guid>
    {
        repository
            .FindAsync(Arg.Any<Expression<Func<TEntity, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var matches = source.Where(ci.Arg<Expression<Func<TEntity, bool>>>().Compile()).ToList();
                return Task.FromResult(matches.FirstOrDefault());
            });
    }

    private static void SetupInsert<TEntity>(IRepository<TEntity, Guid> repository)
        where TEntity : class, IEntity<Guid>
    {
        repository
            .InsertAsync(Arg.Any<TEntity>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(ci.Arg<TEntity>()));
    }

    // ---------- 构造领域服务：注入 LazyServiceProvider 以提供 GuidGenerator ----------

    private MaterialManager CreateMaterialManager()
        => new(_materialRepository, _warehouseRepository, _processRouteRepository, Substitute.For<IRepository<BomHeader, Guid>>(), Substitute.For<IRepository<WorkOrder, Guid>>())
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };

    private ProcessRouteManager CreateProcessRouteManager()
        => new(_processRouteRepository, _materialRepository)
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };

    private ProductionLineManager CreateProductionLineManager()
        => new(_productionLineRepository, _workshopRepository)
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };
}

/// <summary>
/// 最小化的懒加载服务提供器替身：只为领域服务提供 GuidGenerator 等默认值，
/// 避免为了构造 Manager 而启动完整的 ABP 模块容器。
/// </summary>
internal sealed class FakeLazyServiceProvider : IAbpLazyServiceProvider
{
    public object? GetService(Type serviceType) => null;

    public T GetService<T>() => default!;

    public T GetService<T>(T defaultValue) => defaultValue;

    public object GetService(Type serviceType, object defaultValue) => defaultValue;

    public T GetService<T>(Func<IServiceProvider, object> factory) => (T)factory(this);

    public object GetService(Type serviceType, Func<IServiceProvider, object> factory) => factory(this);

    public T LazyGetService<T>() => GetService<T>();

    public T LazyGetService<T>(T defaultValue) => defaultValue;

    public T LazyGetService<T>(Func<IServiceProvider, object> factory) => (T)factory(this);

    public object? LazyGetService(Type serviceType) => GetService(serviceType);

    public object LazyGetService(Type serviceType, object defaultValue) => defaultValue;

    public object LazyGetService(Type serviceType, Func<IServiceProvider, object> factory) => factory(this);

    public T LazyGetRequiredService<T>()
        => GetService<T>() ?? throw new InvalidOperationException($"未注册服务：{typeof(T).FullName}");

    public object LazyGetRequiredService(Type serviceType)
        => GetService(serviceType) ?? throw new InvalidOperationException($"未注册服务：{serviceType.FullName}");

    public object GetRequiredKeyedService(Type serviceType, object? serviceKey) => throw new InvalidOperationException();

    public object? GetKeyedService(Type serviceType, object? serviceKey) => null;
}
