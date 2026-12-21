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
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Mes.M1;

/// <summary>
/// M1-S6 单元测试补齐：S2 领域服务规则全量覆盖。
/// M1DomainServiceTests 已覆盖「编码重复建物料 / 路线产品物料必填与存在 / 物料被路线引用不可删 /
/// 产线车间必填与存在 / 工序序号」；本文件补齐其余分支：
/// 编码与名称的必填和去空格后重复判定、改号/改名对自身的排除、
/// 默认仓库存在性、仓库上级存在性与层级循环、仓库与车间的删除引用校验、
/// 产线换车间与车间内名称唯一、工艺路线名称唯一。
/// 仓储替身按生产代码传入的谓词对内存集合真实过滤，条件写错即可变红。
/// </summary>
public class M1DomainServiceCoverageTests
{
    private readonly IRepository<Material, Guid> _materialRepository = Substitute.For<IRepository<Material, Guid>>();
    private readonly IRepository<Warehouse, Guid> _warehouseRepository = Substitute.For<IRepository<Warehouse, Guid>>();
    private readonly IRepository<Workshop, Guid> _workshopRepository = Substitute.For<IRepository<Workshop, Guid>>();
    private readonly IRepository<ProductionLine, Guid> _productionLineRepository = Substitute.For<IRepository<ProductionLine, Guid>>();
    private readonly IRepository<ProcessRoute, Guid> _processRouteRepository = Substitute.For<IRepository<ProcessRoute, Guid>>();

    // ---------- 规则 1：物料编码必填与租户内唯一 ----------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Material_CheckCodeDuplicatedAsync_Should_Throw_CodeRequired_When_Code_Blank(string code)
    {
        SetupFind(_materialRepository, Array.Empty<Material>());
        var manager = CreateMaterialManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CheckCodeDuplicatedAsync(code));

        ex.Code.ShouldBe(MesDomainErrorCodes.Material.CodeRequired);
    }

    [Fact]
    public async Task Material_CheckCodeDuplicatedAsync_Should_Throw_CodeDuplicated_When_Trimmed_Code_Exists()
    {
        SetupFind(_materialRepository, new[] { new Material(Guid.NewGuid(), "M-001", "螺栓", "个") });
        var manager = CreateMaterialManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CheckCodeDuplicatedAsync("  M-001  "));

        ex.Code.ShouldBe(MesDomainErrorCodes.Material.CodeDuplicated);
        ex.Data["code"].ShouldBe("M-001");
    }

    [Fact]
    public async Task Material_ChangeCodeAsync_Should_Throw_CodeDuplicated_When_New_Code_Taken_By_Another()
    {
        var material = new Material(Guid.NewGuid(), "M-001", "螺栓", "个");
        SetupFind(_materialRepository, new[]
        {
            material,
            new Material(Guid.NewGuid(), "M-002", "螺母", "个")
        });
        var manager = CreateMaterialManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.ChangeCodeAsync(material, "M-002"));

        ex.Code.ShouldBe(MesDomainErrorCodes.Material.CodeDuplicated);
        material.Code.ShouldBe("M-001");
    }

    [Fact]
    public async Task Material_ChangeCodeAsync_Should_Pass_When_Code_Conflicts_Only_With_Self()
    {
        var material = new Material(Guid.NewGuid(), "M-001", "螺栓", "个");
        SetupFind(_materialRepository, new[] { material });
        var manager = CreateMaterialManager();

        await Should.NotThrowAsync(async () => await manager.ChangeCodeAsync(material, "M-001"));

        material.Code.ShouldBe("M-001");
    }

    // ---------- 规则 2：默认仓库必须存在 ----------

    [Fact]
    public async Task Material_CreateAsync_Should_Throw_DefaultWarehouseNotFound_When_Warehouse_Missing()
    {
        SetupFind(_materialRepository, Array.Empty<Material>());
        SetupFind(_warehouseRepository, new[] { new Warehouse(Guid.NewGuid(), "WH-01", "原料仓") });
        var manager = CreateMaterialManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CreateAsync("M-100", "壳体", "件", defaultWarehouseId: Guid.NewGuid()));

        ex.Code.ShouldBe(MesDomainErrorCodes.Material.DefaultWarehouseNotFound);
        await _materialRepository.DidNotReceive()
            .InsertAsync(Arg.Any<Material>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Material_CreateAsync_Should_Bind_DefaultWarehouse_When_Warehouse_Exists()
    {
        var warehouse = new Warehouse(Guid.NewGuid(), "WH-01", "原料仓");
        SetupFind(_materialRepository, Array.Empty<Material>());
        SetupFind(_warehouseRepository, new[] { warehouse });
        SetupInsert(_materialRepository);
        var manager = CreateMaterialManager();

        var material = await manager.CreateAsync(
            "M-101", "壳体毛坯", "件", MaterialCategory.SemiFinished, "HT250", warehouse.Id, 12.5m);

        material.DefaultWarehouseId.ShouldBe(warehouse.Id);
        material.Category.ShouldBe(MaterialCategory.SemiFinished);
        material.Spec.ShouldBe("HT250");
        material.SafetyStockQty.ShouldBe(12.5m);
    }

    [Fact]
    public async Task Material_CreateAsync_Should_Skip_Warehouse_Check_When_DefaultWarehouse_Empty()
    {
        SetupFind(_materialRepository, Array.Empty<Material>());
        SetupFind(_warehouseRepository, Array.Empty<Warehouse>());
        SetupInsert(_materialRepository);
        var manager = CreateMaterialManager();

        var material = await manager.CreateAsync("M-102", "无默认仓物料", "件");

        material.DefaultWarehouseId.ShouldBeNull();
    }

    // ---------- 规则 3：被引用物料不可删除（删除动作不得落到仓储） ----------

    [Fact]
    public async Task Material_DeleteAsync_Should_Throw_InUse_And_Not_Delete_When_Referenced_By_ProcessRoute()
    {
        var material = new Material(Guid.NewGuid(), "M-103", "半成品", "件");
        SetupFind(_processRouteRepository, new[]
        {
            new ProcessRoute(Guid.NewGuid(), material.Id, "半成品工艺路线")
        });
        var manager = CreateMaterialManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.DeleteAsync(material));

        ex.Code.ShouldBe(MesDomainErrorCodes.Material.InUse);
        await _materialRepository.DidNotReceive()
            .DeleteAsync(Arg.Any<Material>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    // ---------- 规则 4：仓库编码必填与租户内唯一 ----------

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Warehouse_CheckCodeDuplicatedAsync_Should_Throw_CodeRequired_When_Code_Blank(string code)
    {
        SetupFind(_warehouseRepository, Array.Empty<Warehouse>());
        var manager = CreateWarehouseManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CheckCodeDuplicatedAsync(code));

        ex.Code.ShouldBe(MesDomainErrorCodes.Warehouse.CodeRequired);
    }

    [Fact]
    public async Task Warehouse_CheckCodeDuplicatedAsync_Should_Throw_CodeDuplicated_When_Trimmed_Code_Exists()
    {
        SetupFind(_warehouseRepository, new[] { new Warehouse(Guid.NewGuid(), "WH-01", "原料仓") });
        var manager = CreateWarehouseManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CheckCodeDuplicatedAsync(" WH-01 "));

        ex.Code.ShouldBe(MesDomainErrorCodes.Warehouse.CodeDuplicated);
        ex.Data["code"].ShouldBe("WH-01");
    }

    [Fact]
    public async Task Warehouse_ChangeCodeAsync_Should_Pass_When_Code_Conflicts_Only_With_Self()
    {
        var warehouse = new Warehouse(Guid.NewGuid(), "WH-01", "原料仓");
        SetupFind(_warehouseRepository, new[] { warehouse });
        var manager = CreateWarehouseManager();

        await Should.NotThrowAsync(async () => await manager.ChangeCodeAsync(warehouse, "WH-01"));

        warehouse.Code.ShouldBe("WH-01");
    }

    // ---------- 规则 5：仓库上级存在性与层级循环 ----------

    [Fact]
    public async Task Warehouse_ChangeParentAsync_Should_Throw_ParentNotFound_When_Parent_Missing()
    {
        SetupFind(_warehouseRepository, Array.Empty<Warehouse>());
        var warehouse = new Warehouse(Guid.NewGuid(), "WH-02", "半成品仓");
        var manager = CreateWarehouseManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.ChangeParentAsync(warehouse, Guid.NewGuid()));

        ex.Code.ShouldBe(MesDomainErrorCodes.Warehouse.ParentNotFound);
    }

    [Fact]
    public async Task Warehouse_ChangeParentAsync_Should_Throw_ParentCircularReference_When_Cycle_Detected()
    {
        var root = new Warehouse(Guid.NewGuid(), "WH-ROOT", "总仓");
        var child = new Warehouse(Guid.NewGuid(), "WH-CHILD", "子仓");
        root.SetParent(child.Id); // 构造出 root -> child 的现有层级
        SetupFind(_warehouseRepository, new[] { root, child });

        var manager = CreateWarehouseManager();
        // 把 root 的上级指向 child 的后代方向，会形成 child -> root -> child 的环
        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.ChangeParentAsync(child, root.Id));

        ex.Code.ShouldBe(MesDomainErrorCodes.Warehouse.ParentCircularReference);
    }

    [Fact]
    public async Task Warehouse_ChangeParentAsync_Should_Set_Root_When_Parent_Is_Empty_Guid()
    {
        var warehouse = new Warehouse(Guid.NewGuid(), "WH-03", "成品仓");
        warehouse.SetParent(Guid.NewGuid());
        SetupFind(_warehouseRepository, new[] { warehouse });
        var manager = CreateWarehouseManager();

        await Should.NotThrowAsync(async () => await manager.ChangeParentAsync(warehouse, Guid.Empty));

        warehouse.ParentId.ShouldBeNull();
    }

    // ---------- 规则 6：仓库删除前的引用校验 ----------

    [Fact]
    public async Task Warehouse_EnsureCanBeDeletedAsync_Should_Throw_InUse_When_Has_Children()
    {
        var parent = new Warehouse(Guid.NewGuid(), "WH-10", "总仓");
        var child = new Warehouse(Guid.NewGuid(), "WH-11", "子仓");
        child.SetParent(parent.Id);
        SetupFind(_warehouseRepository, new[] { parent, child });
        SetupFind(_materialRepository, Array.Empty<Material>());
        var manager = CreateWarehouseManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.EnsureCanBeDeletedAsync(parent));

        ex.Code.ShouldBe(MesDomainErrorCodes.Warehouse.InUse);
    }

    [Fact]
    public async Task Warehouse_EnsureCanBeDeletedAsync_Should_Throw_InUse_When_Referenced_By_Material()
    {
        var warehouse = new Warehouse(Guid.NewGuid(), "WH-12", "原料仓");
        var material = new Material(Guid.NewGuid(), "M-200", "螺栓", "个");
        material.SetDefaultWarehouse(warehouse.Id);
        SetupFind(_warehouseRepository, new[] { warehouse });
        SetupFind(_materialRepository, new[] { material });
        var manager = CreateWarehouseManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.EnsureCanBeDeletedAsync(warehouse));

        ex.Code.ShouldBe(MesDomainErrorCodes.Warehouse.InUse);
    }

    [Fact]
    public async Task Warehouse_EnsureCanBeDeletedAsync_Should_Pass_When_No_Reference()
    {
        var warehouse = new Warehouse(Guid.NewGuid(), "WH-13", "闲置仓");
        SetupFind(_warehouseRepository, new[] { warehouse });
        SetupFind(_materialRepository, new[] { new Material(Guid.NewGuid(), "M-201", "螺母", "个") });
        var manager = CreateWarehouseManager();

        await Should.NotThrowAsync(async () => await manager.EnsureCanBeDeletedAsync(warehouse));
    }

    // ---------- 规则 7：车间名称唯一与删除引用校验 ----------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Workshop_CheckNameDuplicatedAsync_Should_Throw_NameRequired_When_Name_Blank(string name)
    {
        SetupFind(_workshopRepository, Array.Empty<Workshop>());
        var manager = CreateWorkshopManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CheckNameDuplicatedAsync(name));

        ex.Code.ShouldBe(MesDomainErrorCodes.Workshop.NameRequired);
    }

    [Fact]
    public async Task Workshop_CheckNameDuplicatedAsync_Should_Throw_NameDuplicated_When_Trimmed_Name_Exists()
    {
        SetupFind(_workshopRepository, new[] { new Workshop(Guid.NewGuid(), "机加车间") });
        var manager = CreateWorkshopManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CheckNameDuplicatedAsync(" 机加车间 "));

        ex.Code.ShouldBe(MesDomainErrorCodes.Workshop.NameDuplicated);
        ex.Data["name"].ShouldBe("机加车间");
    }

    [Fact]
    public async Task Workshop_CheckNameDuplicatedAsync_Should_Pass_When_Name_Conflicts_Only_With_Self()
    {
        var workshop = new Workshop(Guid.NewGuid(), "机加车间");
        SetupFind(_workshopRepository, new[] { workshop });
        var manager = CreateWorkshopManager();

        await Should.NotThrowAsync(
            async () => await manager.CheckNameDuplicatedAsync("机加车间", workshop.Id));
    }

    [Fact]
    public async Task Workshop_EnsureCanBeDeletedAsync_Should_Throw_InUse_When_Has_ProductionLines()
    {
        var workshop = new Workshop(Guid.NewGuid(), "机加车间");
        SetupFind(_productionLineRepository, new[]
        {
            new ProductionLine(Guid.NewGuid(), "机加一线", workshop.Id)
        });
        var manager = CreateWorkshopManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.EnsureCanBeDeletedAsync(workshop));

        ex.Code.ShouldBe(MesDomainErrorCodes.Workshop.InUse);
    }

    [Fact]
    public async Task Workshop_DeleteAsync_Should_Not_Delete_When_Has_ProductionLines()
    {
        var workshop = new Workshop(Guid.NewGuid(), "机加车间");
        SetupFind(_productionLineRepository, new[]
        {
            new ProductionLine(Guid.NewGuid(), "机加二线", workshop.Id)
        });
        var manager = CreateWorkshopManager();

        await Should.ThrowAsync<BusinessException>(async () => await manager.DeleteAsync(workshop));

        await _workshopRepository.DidNotReceive()
            .DeleteAsync(Arg.Any<Workshop>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Workshop_EnsureCanBeDeletedAsync_Should_Pass_When_No_ProductionLine()
    {
        var workshop = new Workshop(Guid.NewGuid(), "装配车间");
        SetupFind(_productionLineRepository, Array.Empty<ProductionLine>());
        var manager = CreateWorkshopManager();

        await Should.NotThrowAsync(async () => await manager.EnsureCanBeDeletedAsync(workshop));
    }

    // ---------- 规则 8：产线名称同一车间内唯一 ----------

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task ProductionLine_CheckNameDuplicatedAsync_Should_Throw_NameRequired_When_Name_Blank(string name)
    {
        SetupFind(_productionLineRepository, Array.Empty<ProductionLine>());
        var manager = CreateProductionLineManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CheckNameDuplicatedAsync(Guid.NewGuid(), name));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProductionLine.NameRequired);
    }

    [Fact]
    public async Task ProductionLine_CheckNameDuplicatedAsync_Should_Throw_NameDuplicated_Within_Same_Workshop()
    {
        var workshopId = Guid.NewGuid();
        SetupFind(_productionLineRepository, new[]
        {
            new ProductionLine(Guid.NewGuid(), "机加一线", workshopId)
        });
        var manager = CreateProductionLineManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CheckNameDuplicatedAsync(workshopId, " 机加一线 "));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProductionLine.NameDuplicated);
        ex.Data["name"].ShouldBe("机加一线");
    }

    [Fact]
    public async Task ProductionLine_CheckNameDuplicatedAsync_Should_Pass_When_Same_Name_In_Other_Workshop()
    {
        var workshopId = Guid.NewGuid();
        SetupFind(_productionLineRepository, new[]
        {
            new ProductionLine(Guid.NewGuid(), "机加一线", Guid.NewGuid())
        });
        var manager = CreateProductionLineManager();

        await Should.NotThrowAsync(
            async () => await manager.CheckNameDuplicatedAsync(workshopId, "机加一线"));
    }

    [Fact]
    public async Task ProductionLine_ChangeWorkshopAsync_Should_Throw_WorkshopNotFound_When_Target_Missing()
    {
        SetupFind(_workshopRepository, Array.Empty<Workshop>());
        var line = new ProductionLine(Guid.NewGuid(), "机加一线", Guid.NewGuid());
        var manager = CreateProductionLineManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.ChangeWorkshopAsync(line, Guid.NewGuid()));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProductionLine.WorkshopNotFound);
    }

    [Fact]
    public async Task ProductionLine_ChangeWorkshopAsync_Should_Throw_NameDuplicated_When_Target_Workshop_Has_Same_Name()
    {
        var targetWorkshop = new Workshop(Guid.NewGuid(), "装配车间");
        SetupFind(_workshopRepository, new[] { targetWorkshop });
        SetupFind(_productionLineRepository, new[]
        {
            new ProductionLine(Guid.NewGuid(), "装配一线", targetWorkshop.Id)
        });
        var line = new ProductionLine(Guid.NewGuid(), "装配一线", Guid.NewGuid());
        var manager = CreateProductionLineManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.ChangeWorkshopAsync(line, targetWorkshop.Id));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProductionLine.NameDuplicated);
        line.WorkshopId.ShouldNotBe(targetWorkshop.Id);
    }

    [Fact]
    public async Task ProductionLine_ChangeWorkshopAsync_Should_Move_Line_When_Target_Workshop_Free()
    {
        var targetWorkshop = new Workshop(Guid.NewGuid(), "装配车间");
        SetupFind(_workshopRepository, new[] { targetWorkshop });
        SetupFind(_productionLineRepository, Array.Empty<ProductionLine>());
        var line = new ProductionLine(Guid.NewGuid(), "装配一线", Guid.NewGuid());
        var manager = CreateProductionLineManager();

        await Should.NotThrowAsync(async () => await manager.ChangeWorkshopAsync(line, targetWorkshop.Id));

        line.WorkshopId.ShouldBe(targetWorkshop.Id);
    }

    [Fact]
    public async Task ProductionLine_GetListByWorkshopAsync_Should_Return_Empty_When_WorkshopId_Not_Provided()
    {
        var manager = CreateProductionLineManager();

        var empty = await manager.GetListByWorkshopAsync(null);
        var emptyGuid = await manager.GetListByWorkshopAsync(Guid.Empty);

        empty.ShouldBeEmpty();
        emptyGuid.ShouldBeEmpty();
    }

    // ---------- 规则 9：工艺路线名称唯一 ----------

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ProcessRoute_CheckNameDuplicatedAsync_Should_Throw_NameRequired_When_Name_Blank(string name)
    {
        SetupFind(_processRouteRepository, Array.Empty<ProcessRoute>());
        var manager = CreateProcessRouteManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CheckNameDuplicatedAsync(name));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProcessRoute.NameRequired);
    }

    [Fact]
    public async Task ProcessRoute_CheckNameDuplicatedAsync_Should_Throw_NameDuplicated_When_Trimmed_Name_Exists()
    {
        SetupFind(_processRouteRepository, new[]
        {
            new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "壳体加工路线")
        });
        var manager = CreateProcessRouteManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CheckNameDuplicatedAsync(" 壳体加工路线 "));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProcessRoute.NameDuplicated);
    }

    [Fact]
    public async Task ProcessRoute_RenameAsync_Should_Pass_When_Name_Conflicts_Only_With_Self()
    {
        var route = new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "壳体加工路线");
        SetupFind(_processRouteRepository, new[] { route });
        var manager = CreateProcessRouteManager();

        await Should.NotThrowAsync(async () => await manager.RenameAsync(route, "壳体加工路线"));

        route.Name.ShouldBe("壳体加工路线");
    }

    [Fact]
    public async Task ProcessRoute_RenameAsync_Should_Throw_NameDuplicated_When_Other_Route_Takes_Name()
    {
        var route = new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "壳体加工路线");
        SetupFind(_processRouteRepository, new[]
        {
            route,
            new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "齿轮加工路线")
        });
        var manager = CreateProcessRouteManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.RenameAsync(route, "齿轮加工路线"));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProcessRoute.NameDuplicated);
        route.Name.ShouldBe("壳体加工路线");
    }

    [Fact]
    public async Task ProcessRoute_ChangeProductMaterialAsync_Should_Throw_ProductMaterialNotFound()
    {
        SetupFind(_materialRepository, new[] { new Material(Guid.NewGuid(), "M-300", "成品", "台") });
        var route = new ProcessRoute(Guid.NewGuid(), Guid.NewGuid(), "壳体加工路线");
        var manager = CreateProcessRouteManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.ChangeProductMaterialAsync(route, Guid.NewGuid()));

        ex.Code.ShouldBe(MesDomainErrorCodes.ProcessRoute.ProductMaterialNotFound);
    }

    // ---------- 仓储替身：按谓词对内存集合真实过滤 ----------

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

    // ---------- 构造领域服务 ----------

    private MaterialManager CreateMaterialManager()
        => new(_materialRepository, _warehouseRepository, _processRouteRepository, Substitute.For<IRepository<BomHeader, Guid>>(), Substitute.For<IRepository<WorkOrder, Guid>>())
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };

    private WarehouseManager CreateWarehouseManager()
        => new(warehouseRepository: _warehouseRepository, materialRepository: _materialRepository)
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };

    private WorkshopManager CreateWorkshopManager()
        => new(workshopRepository: _workshopRepository, productionLineRepository: _productionLineRepository)
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };

    private ProductionLineManager CreateProductionLineManager()
        => new(_productionLineRepository, _workshopRepository)
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };

    private ProcessRouteManager CreateProcessRouteManager()
        => new(_processRouteRepository, _materialRepository)
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };
}
