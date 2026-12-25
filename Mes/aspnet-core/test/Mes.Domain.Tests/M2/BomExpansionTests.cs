using System;
using System.Collections.Generic;
using System.Linq;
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
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;
using Xunit;

namespace Mes.M2;

/// <summary>
/// M2-S2 领域层单元测试：BOM 多级展开（T-BOM-01 ~ T-BOM-06）与生效版本查询、物料删除引用回补。
/// 仓储用 NSubstitute 替身，替身按传入谓词对内存集合真实过滤，
/// 因此"条件写错/漏写"的生产代码会真实红灯；不依赖数据库，断言统一使用 BusinessException.Code。
/// 时钟固定为 2026-12-18，避免生效日期断言随真实时间漂移。
/// </summary>
public class BomExpansionTests
{
    private static readonly DateTime Today = new(2026, 12, 18);
    private static readonly DateTime Yesterday = Today.AddDays(-1);

    // 演示数据（M2-S7 验收同款）：成品控制器 → 外壳组件 / 电机总成 → 螺丝
    private static readonly Guid Product = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000001");
    private static readonly Guid Shell = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000002");
    private static readonly Guid Motor = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000003");
    private static readonly Guid Screw = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000004");
    private static readonly Guid Board = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000005");
    private static readonly Guid Chip = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000006");
    private static readonly Guid Bolt = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000007");
    private static readonly Guid Nut = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000008");

    private readonly IRepository<BomHeader, Guid> _bomHeaderRepository = Substitute.For<IRepository<BomHeader, Guid>>();
    private readonly IRepository<Material, Guid> _materialRepository = Substitute.For<IRepository<Material, Guid>>();
    private readonly IRepository<Warehouse, Guid> _warehouseRepository = Substitute.For<IRepository<Warehouse, Guid>>();
    private readonly IRepository<ProcessRoute, Guid> _processRouteRepository = Substitute.For<IRepository<ProcessRoute, Guid>>();
    private readonly IClock _clock = Substitute.For<IClock>();

    public BomExpansionTests()
    {
        _clock.Now.Returns(Today);
    }

    // ---------- T-BOM-01：三层 BOM 全量展开 ----------

    [Fact]
    public async Task Expand_ThreeLevelBom_Should_ReturnAllDescendants_WithCorrectLevelAndUsage()
    {
        var root = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m), (Motor, 2m, 0m)));
        SetupHeaders(
            root,
            Approved(Draft(Shell, "V1.0", (Board, 3m, 0m))),
            Approved(Draft(Motor, "V1.0", (Chip, 2m, 0m))));

        var result = await CreateExpansionService().ExpandAsync(root, includeLossRate: false);

        result.Items.Count.ShouldBe(4);
        Item(result, Shell).Level.ShouldBe(1);
        Item(result, Shell).TotalUsage.ShouldBe(1m);
        Item(result, Motor).Level.ShouldBe(1);
        Item(result, Motor).TotalUsage.ShouldBe(2m);
        Item(result, Board).Level.ShouldBe(2);
        Item(result, Board).TotalUsage.ShouldBe(3m);
        Item(result, Chip).Level.ShouldBe(2);
        Item(result, Chip).TotalUsage.ShouldBe(4m);
        result.MaxLevelReached.ShouldBeFalse();
    }

    // ---------- T-BOM-02：同一子件跨两个分支出现，用量求和 ----------

    [Fact]
    public async Task Expand_SameChildInTwoBranches_Should_SumUsage_InsteadOfTakingMax()
    {
        // 根 → [外壳组件 1, 电机总成 1]；两者各消耗 4 个螺丝 → 8
        var root = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m), (Motor, 1m, 0m)));
        SetupHeaders(
            root,
            Approved(Draft(Shell, "V1.0", (Screw, 4m, 0m))),
            Approved(Draft(Motor, "V1.0", (Screw, 4m, 0m))));

        var result = await CreateExpansionService().ExpandAsync(root, includeLossRate: false);

        Item(result, Screw).TotalUsage.ShouldBe(8m);
        Item(result, Screw).Level.ShouldBe(2);
    }

    // ---------- 展开结果缓存：同一父件的 BOM 一轮展开内只查一次，命中可观测 ----------

    [Fact]
    public async Task Expand_RepeatedParent_Should_ReuseCachedHeader_And_ExposeHitCount()
    {
        // 螺丝同时挂在外壳组件与电机总成下 → 螺丝的 BOM 只需查一次
        var root = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m), (Motor, 1m, 0m)));
        SetupHeaders(
            root,
            Approved(Draft(Shell, "V1.0", (Screw, 1m, 0m))),
            Approved(Draft(Motor, "V1.0", (Screw, 1m, 0m))),
            Approved(Draft(Screw, "V1.0", (Bolt, 1m, 0m))));

        var result = await CreateExpansionService().ExpandAsync(root, includeLossRate: false);

        // 根头直接取自传入实体、不查库；其余父件各查一次：Shell、Motor、Screw、Bolt
        result.HeaderCacheMisses.ShouldBe(4);
        // Screw 与 Bolt 各被两个分支引用，第二次直接命中缓存
        result.HeaderCacheHits.ShouldBe(2);
        Item(result, Bolt).TotalUsage.ShouldBe(2m);
    }

    // ---------- T-BOM-03：环形引用 A→B→A ----------

    [Fact]
    public async Task Expand_CircularReference_Should_ThrowCircularReference_WithoutStackOverflow()
    {
        var root = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        // 外壳组件的 BOM 又把成品控制器当子件，构成 P → Shell → P
        SetupHeaders(
            root,
            Approved(Draft(Shell, "V1.0", (Product, 1m, 0m))));

        var act = async () => await CreateExpansionService().ExpandAsync(root, includeLossRate: false);

        var ex = await Should.ThrowAsync<BusinessException>(act);
        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.CircularReference);
        ex.Data["path"].ShouldNotBeNull();
    }

    // ---------- T-BOM-04：自引用 A→A ----------

    [Fact]
    public async Task AddLine_SelfReference_Should_ThrowSelfReference()
    {
        SetupMaterials(Product, Shell);
        var manager = CreateBomManager();
        var header = Draft(Product, "V1.0");

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.AddLineAsync(header, Product, 1m));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.SelfReference);
    }

    [Fact]
    public async Task EnsureNoCircularReference_SelfReference_Should_ThrowSelfReference()
    {
        var manager = CreateBomManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.EnsureNoCircularReferenceAsync(Product, Product));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.SelfReference);
    }

    [Fact]
    public async Task EnsureNoCircularReference_IndirectLoop_Should_ThrowCircularReference()
    {
        SetupHeaders(Approved(Draft(Shell, "V1.0", (Product, 1m, 0m))));
        var manager = CreateBomManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.EnsureNoCircularReferenceAsync(Product, Shell));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.CircularReference);
    }

    // ---------- T-BOM-05：损耗率折算（逐层累乘，D-M2-4） ----------

    [Fact]
    public async Task Expand_WithLossRate_Should_MultiplyLossLayerByLayer()
    {
        // 根 → 外壳组件(2, 5%)；外壳组件 → 电路板(3, 10%)
        var root = Approved(Draft(Product, "V1.0", (Shell, 2m, 0.05m)));
        SetupHeaders(root, Approved(Draft(Shell, "V1.0", (Board, 3m, 0.10m))));

        var result = await CreateExpansionService().ExpandAsync(root, includeLossRate: true);

        // 2 × 1.05 = 2.1；2 × 1.05 × 3 × 1.10 = 6.93
        Item(result, Shell).TotalUsage.ShouldBe(2.1m);
        Item(result, Board).TotalUsage.ShouldBe(6.93m);
    }

    [Fact]
    public async Task Expand_WithoutLossRate_Should_IgnoreLossRate()
    {
        var root = Approved(Draft(Product, "V1.0", (Shell, 2m, 0.05m)));
        SetupHeaders(root, Approved(Draft(Shell, "V1.0", (Board, 3m, 0.10m))));

        var result = await CreateExpansionService().ExpandAsync(root, includeLossRate: false);

        Item(result, Shell).TotalUsage.ShouldBe(2m);
        Item(result, Board).TotalUsage.ShouldBe(6m);
    }

    // ---------- T-BOM-06：深度超过 maxLevel 截断 ----------

    [Fact]
    public async Task Expand_ExceedMaxLevel_Should_Truncate_And_FlagMaxLevelReached()
    {
        // 四层链：P → 外壳 → 电机 → 电路板 → 芯片
        var root = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        SetupHeaders(
            root,
            Approved(Draft(Shell, "V1.0", (Motor, 1m, 0m))),
            Approved(Draft(Motor, "V1.0", (Board, 1m, 0m))),
            Approved(Draft(Board, "V1.0", (Chip, 1m, 0m))));

        var result = await CreateExpansionService().ExpandAsync(root, maxLevel: 2, includeLossRate: false);

        result.MaxLevelReached.ShouldBeTrue();
        result.ReachedLevel.ShouldBe(2);
        result.Items.Count.ShouldBe(2);
        Item(result, Shell).Level.ShouldBe(1);
        Item(result, Motor).Level.ShouldBe(2);
        result.Items.Any(i => i.MaterialId == Board).ShouldBeFalse();
    }

    [Fact]
    public async Task Expand_WithoutTruncation_Should_NotFlagMaxLevelReached()
    {
        var root = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        SetupHeaders(root, Approved(Draft(Shell, "V1.0", (Screw, 1m, 0m))));

        var result = await CreateExpansionService().ExpandAsync(root, maxLevel: 10, includeLossRate: false);

        result.MaxLevelReached.ShouldBeFalse();
        result.ReachedLevel.ShouldBe(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public async Task Expand_MaxLevelOutOfRange_Should_ThrowMaxLevelInvalid(int maxLevel)
    {
        var root = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        SetupHeaders(root);

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await CreateExpansionService().ExpandAsync(root, maxLevel: maxLevel));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.MaxLevelInvalid);
        // 本地化模板占位符 {min}/{max}/{value} 必须与 WithData 键名一致，否则 {maxLimit} 会原样回显
        ex.Data["min"].ShouldBe(1);
        ex.Data["max"].ShouldBe(20);
        ex.Data["value"].ShouldBe(maxLevel);
    }

    [Fact]
    public async Task Expand_DraftHeader_Should_BeExpandable_WithoutActiveVersionCheck()
    {
        // D-M2-6：按头 id 展开不校验生效状态，允许 Draft 试算
        var root = Draft(Product, "V1.0", (Shell, 1m, 0m));
        SetupHeaders(root);

        var result = await CreateExpansionService().ExpandAsync(root, includeLossRate: false);

        Item(result, Shell).TotalUsage.ShouldBe(1m);
    }

    // ---------- T-BOM-07（领域侧）：按产品取生效版本 ----------

    [Fact]
    public async Task GetActiveVersion_Should_ThrowNoActiveVersion_When_NoApprovedHeader()
    {
        SetupHeaders(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        var manager = CreateBomManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.GetActiveVersionAsync(Product));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.NoActiveVersion);
    }

    [Fact]
    public async Task GetActiveVersion_Should_IgnoreFutureEffectiveDate()
    {
        var future = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        future.SetEffectiveDate(Today.AddDays(1));
        SetupHeaders(future);
        var manager = CreateBomManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.GetActiveVersionAsync(Product));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.NoActiveVersion);
    }

    [Fact]
    public async Task GetActiveVersion_Should_PickLatestEffectiveApprovedHeader()
    {
        var older = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        older.SetEffectiveDate(Yesterday.AddDays(-10));
        var newer = Approved(Draft(Product, "V2.0", (Shell, 2m, 0m)));
        newer.SetEffectiveDate(Yesterday);
        SetupHeaders(older, newer);
        var manager = CreateBomManager();

        var active = await manager.GetActiveVersionAsync(Product);

        active.VersionNo.ShouldBe("V2.0");
    }

    // ---------- T-BOM-08：已审批 BOM 不允许修改 ----------

    [Fact]
    public async Task ApprovedBom_AddLine_Should_ThrowNotEditable()
    {
        SetupMaterials(Product, Shell, Board);
        var manager = CreateBomManager();
        var header = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        SetupHeaders(header);

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.AddLineAsync(header, Board, 1m));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.NotEditable);
    }

    [Fact]
    public void ApprovedBom_ChangeLineQuantity_Should_ThrowNotEditable()
    {
        var header = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        var lineId = header.Lines.Single().Id;

        var ex = Should.Throw<BusinessException>(() => header.ChangeLineQuantity(lineId, 5m));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.NotEditable);
    }

    // ---------- 回补：物料删除引用校验（回归 1.1.10 / A13） ----------

    [Fact]
    public async Task Material_Delete_Should_ThrowInUse_When_Referenced_As_BomProduct()
    {
        var material = new Material(Product, "FG-001", "成品控制器", "台");
        SetupMaterials(Product);
        SetupHeaders(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        var manager = CreateMaterialManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.EnsureCanBeDeletedAsync(material));

        ex.Code.ShouldBe(MesDomainErrorCodes.Material.InUse);
    }

    [Fact]
    public async Task Material_Delete_Should_ThrowInUse_When_Referenced_As_BomChild()
    {
        var material = new Material(Shell, "SA-001", "外壳组件", "个");
        SetupMaterials(Shell);
        SetupHeaders(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        var manager = CreateMaterialManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.EnsureCanBeDeletedAsync(material));

        ex.Code.ShouldBe(MesDomainErrorCodes.Material.InUse);
    }

    [Fact]
    public async Task Material_Delete_Should_Pass_When_NotReferenced()
    {
        var material = new Material(Bolt, "RM-BT-001", "螺栓", "个");
        SetupMaterials(Bolt);
        SetupHeaders(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        var manager = CreateMaterialManager();

        await Should.NotThrowAsync(async () => await manager.EnsureCanBeDeletedAsync(material));
    }

    // ---------- M2-S6 门禁：环形引用全链路（自引用 / 二级环 / 三级环） ----------

    [Fact]
    public async Task EnsureNoCircularReference_ThirdLevelLoop_Should_ThrowCircularReference()
    {
        // P → 外壳 → 电机 → P，环长 3，须在加线时就拦下
        SetupHeaders(
            Approved(Draft(Shell, "V1.0", (Motor, 1m, 0m))),
            Approved(Draft(Motor, "V1.0", (Product, 1m, 0m))));
        var manager = CreateBomManager();

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.EnsureNoCircularReferenceAsync(Product, Shell));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.CircularReference);
        ex.Data["path"].ShouldNotBeNull();
        ex.Data["path"]!.ToString()!.ShouldContain("->");
    }

    [Fact]
    public async Task Expand_ThirdLevelLoop_Should_ThrowCircularReference()
    {
        var root = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        SetupHeaders(
            root,
            Approved(Draft(Shell, "V1.0", (Motor, 1m, 0m))),
            Approved(Draft(Motor, "V1.0", (Product, 1m, 0m))));

        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await CreateExpansionService().ExpandAsync(root, includeLossRate: false));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.CircularReference);
    }

    // ---------- M2-S6 门禁：同产品多版本并存（D-M2-3） ----------

    [Fact]
    public async Task SameProduct_Should_Allow_MultipleVersions_But_OnlyOneApproved()
    {
        var approved = Approved(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        approved.SetEffectiveDate(Yesterday.AddDays(-5));
        var pending = Draft(Product, "V2.0", (Shell, 2m, 0m));
        pending.Submit();
        var draft = Draft(Product, "V3.0", (Shell, 3m, 0m));
        SetupHeaders(approved, pending, draft);
        var manager = CreateBomManager();

        // 三个版本并存，生效版本仍唯一取自 Approved
        (await manager.GetActiveVersionAsync(Product)).VersionNo.ShouldBe("V1.0");

        // 再审批第二条必须被拦下
        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.ApproveAsync(pending));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.ApprovedVersionConflict);
        ex.Data["productMaterialId"].ShouldBe(Product);
    }

    [Fact]
    public async Task CheckVersionDuplicated_SameProductSameVersion_Should_Throw()
    {
        SetupHeaders(Draft(Product, "V1.0", (Shell, 1m, 0m)));
        var manager = CreateBomManager();

        // 前后空白应被 Trim 后比对
        var ex = await Should.ThrowAsync<BusinessException>(
            async () => await manager.CheckVersionDuplicatedAsync(Product, " V1.0 "));

        ex.Code.ShouldBe(MesDomainErrorCodes.Bom.VersionDuplicated);
        ex.Data["versionNo"].ShouldBe("V1.0");
    }

    [Fact]
    public async Task CheckVersionDuplicated_ExcludeSelfOrOtherProduct_Should_Pass()
    {
        var header = Draft(Product, "V1.0", (Shell, 1m, 0m));
        SetupHeaders(header, Draft(Shell, "V1.0", (Board, 1m, 0m)));
        var manager = CreateBomManager();

        // 改自身版本号不与自己冲突
        await Should.NotThrowAsync(async () =>
            await manager.CheckVersionDuplicatedAsync(Product, "V1.0", header.Id));

        // 同版本号挂在不同产品上互不影响
        await Should.NotThrowAsync(async () =>
            await manager.CheckVersionDuplicatedAsync(Motor, "V1.0"));
    }

    // ---------- 构造与替身辅助 ----------

    private static BomExpansionItem Item(BomExpansionResult result, Guid materialId)
    {
        var item = result.Items.SingleOrDefault(i => i.MaterialId == materialId);
        item.ShouldNotBeNull($"展开结果中缺少物料 {materialId}");
        return item!;
    }

    private static BomHeader Draft(
        Guid productMaterialId,
        string versionNo,
        params (Guid Child, decimal Quantity, decimal LossRate)[] lines)
    {
        var header = new BomHeader(Guid.NewGuid(), productMaterialId, versionNo);
        foreach (var (child, quantity, lossRate) in lines)
        {
            header.AddLine(Guid.NewGuid(), child, quantity, lossRate);
        }

        return header;
    }

    private static BomHeader Approved(BomHeader header)
    {
        header.Submit();
        header.Approve();
        return header;
    }

    private void SetupHeaders(params BomHeader[] headers)
    {
        _bomHeaderRepository
            .GetListAsync(
                Arg.Any<Expression<Func<BomHeader, bool>>>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var predicate = ci.Arg<Expression<Func<BomHeader, bool>>>().Compile();
                return Task.FromResult(headers.Where(predicate).ToList());
            });

        _bomHeaderRepository
            .FindAsync(
                Arg.Any<Expression<Func<BomHeader, bool>>>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var predicate = ci.Arg<Expression<Func<BomHeader, bool>>>().Compile();
                return Task.FromResult(headers.FirstOrDefault(predicate));
            });
    }

    private void SetupMaterials(params Guid[] materialIds)
    {
        var materials = materialIds
            .Select(id => new Material(id, $"M-{id.ToString()[..8]}", "测试物料", "个"))
            .ToArray();

        _materialRepository
            .FindAsync(
                Arg.Any<Expression<Func<Material, bool>>>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var predicate = ci.Arg<Expression<Func<Material, bool>>>().Compile();
                return Task.FromResult(materials.FirstOrDefault(predicate));
            });

        _processRouteRepository
            .FindAsync(
                Arg.Any<Expression<Func<ProcessRoute, bool>>>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ProcessRoute?>(null));
    }

    private BomExpansionService CreateExpansionService()
        => new(_bomHeaderRepository, _clock)
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };

    private BomManager CreateBomManager()
        => new(_bomHeaderRepository, _materialRepository, _clock)
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };

    private MaterialManager CreateMaterialManager()
        => new(_materialRepository, _warehouseRepository, _processRouteRepository, _bomHeaderRepository, Substitute.For<IRepository<WorkOrder, Guid>>())
        {
            LazyServiceProvider = new FakeLazyServiceProvider()
        };
}
