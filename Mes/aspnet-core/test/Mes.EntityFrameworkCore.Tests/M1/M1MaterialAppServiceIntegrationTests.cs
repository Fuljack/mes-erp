using System;
using System.Linq;
using System.Threading.Tasks;
using Mes.EntityFrameworkCore;
using Mes.Materials;
using Mes.ProcessRoutes;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Mes.M1;

/// <summary>
/// M1-S6 集成测试：物料 CRUD + 编码重复冲突。
/// 基于 SQLite 内存库（真实 EF Core 映射、唯一索引 uk_materials_tenant_code 与 ABP 多租户过滤器），
/// 走应用服务层（MaterialAppService → MaterialManager → Material 聚合）全链路，
/// 用于验证「领域校验 + 数据库唯一索引」双层防线在真实持久化下同样成立。
/// </summary>
[Collection(MesTestConsts.CollectionDefinitionName)]
public class M1MaterialAppServiceIntegrationTests : MesEntityFrameworkCoreTestBase
{
    private readonly IMaterialAppService _materialAppService;
    private readonly IRepository<ProcessRoute, Guid> _processRouteRepository;

    public M1MaterialAppServiceIntegrationTests()
    {
        _materialAppService = GetRequiredService<IMaterialAppService>();
        _processRouteRepository = GetRequiredService<IRepository<ProcessRoute, Guid>>();
    }

    [Fact]
    public async Task Create_Should_Persist_Material_And_Return_Detail()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _materialAppService.CreateAsync(NewMaterial("M-IT-001", "壳体毛坯"));

            created.Id.ShouldNotBe(Guid.Empty);
            created.Code.ShouldBe("M-IT-001");

            var detail = await _materialAppService.GetAsync(created.Id);
            detail.Code.ShouldBe("M-IT-001");
            detail.Name.ShouldBe("壳体毛坯");
            detail.Unit.ShouldBe("件");
            detail.Spec.ShouldBe("HT250");
            detail.SafetyStockQty.ShouldBe(10m);
            detail.IsActive.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task Create_Should_Throw_CodeDuplicated_When_Code_Already_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _materialAppService.CreateAsync(NewMaterial("M-IT-DUP", "壳体毛坯"));
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var ex = await Should.ThrowAsync<BusinessException>(
                async () => await _materialAppService.CreateAsync(NewMaterial("M-IT-DUP", "另一个物料")));

            ex.Code.ShouldBe(MesDomainErrorCodes.Material.CodeDuplicated);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var list = await _materialAppService.GetListAsync(new GetMaterialsInput { Filter = "M-IT-DUP" });
            list.TotalCount.ShouldBe(1);
        });
    }

    [Fact]
    public async Task Create_Should_Throw_CodeDuplicated_When_Code_Differs_Only_By_Whitespace()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _materialAppService.CreateAsync(NewMaterial("M-IT-TRIM", "壳体毛坯"));
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var ex = await Should.ThrowAsync<BusinessException>(
                async () => await _materialAppService.CreateAsync(NewMaterial("  M-IT-TRIM  ", "壳体毛坯二代")));

            ex.Code.ShouldBe(MesDomainErrorCodes.Material.CodeDuplicated);
        });
    }

    [Fact]
    public async Task Update_Should_Persist_Changed_Fields()
    {
        var id = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _materialAppService.CreateAsync(NewMaterial("M-IT-UPD", "壳体毛坯"));
            id = created.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewMaterial("M-IT-UPD", "壳体毛坯-改");
            input.Unit = "套";
            input.Spec = "HT300";
            input.SafetyStockQty = 25.5m;
            input.IsActive = false;

            await _materialAppService.UpdateAsync(id, input);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var detail = await _materialAppService.GetAsync(id);
            detail.Name.ShouldBe("壳体毛坯-改");
            detail.Unit.ShouldBe("套");
            detail.Spec.ShouldBe("HT300");
            detail.SafetyStockQty.ShouldBe(25.5m);
            detail.IsActive.ShouldBeFalse();
            detail.Code.ShouldBe("M-IT-UPD");
        });
    }

    [Fact]
    public async Task Update_Should_Throw_CodeDuplicated_When_New_Code_Taken_By_Another_Material()
    {
        var firstId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var first = await _materialAppService.CreateAsync(NewMaterial("M-IT-A", "物料A"));
            await _materialAppService.CreateAsync(NewMaterial("M-IT-B", "物料B"));
            firstId = first.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewMaterial("M-IT-B", "物料A");
            var ex = await Should.ThrowAsync<BusinessException>(
                async () => await _materialAppService.UpdateAsync(firstId, input));

            ex.Code.ShouldBe(MesDomainErrorCodes.Material.CodeDuplicated);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var detail = await _materialAppService.GetAsync(firstId);
            detail.Code.ShouldBe("M-IT-A");
        });
    }

    [Fact]
    public async Task GetList_Should_Filter_By_Keyword_And_Return_Expected_TotalCount()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _materialAppService.CreateAsync(NewMaterial("M-IT-L1", "螺栓M8"));
            await _materialAppService.CreateAsync(NewMaterial("M-IT-L2", "螺栓M10"));
            await _materialAppService.CreateAsync(NewMaterial("M-IT-L3", "螺母M8"));
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var filtered = await _materialAppService.GetListAsync(new GetMaterialsInput { Filter = "螺栓" });
            filtered.TotalCount.ShouldBe(2);
            filtered.Items.Count.ShouldBe(2);

            var paged = await _materialAppService.GetListAsync(new GetMaterialsInput
            {
                Filter = "M-IT-L",
                Sorting = "code desc",
                MaxResultCount = 2,
                SkipCount = 0
            });
            paged.TotalCount.ShouldBe(3);
            paged.Items.Count.ShouldBe(2);
            paged.Items[0].Code.ShouldBe("M-IT-L3");
        });
    }

    [Fact]
    public async Task Delete_Should_Remove_Material()
    {
        var id = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _materialAppService.CreateAsync(NewMaterial("M-IT-DEL", "待删物料"));
            id = created.Id;
        });

        await WithUnitOfWorkAsync(async () => await _materialAppService.DeleteAsync(id));

        await WithUnitOfWorkAsync(async () =>
        {
            await Should.ThrowAsync<EntityNotFoundException>(
                async () => await _materialAppService.GetAsync(id));
        });
    }

    [Fact]
    public async Task Delete_Should_Throw_InUse_When_Material_Referenced_By_ProcessRoute()
    {
        var materialId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _materialAppService.CreateAsync(NewMaterial("M-IT-REF", "被引用物料"));
            materialId = created.Id;
            await _processRouteRepository.InsertAsync(
                new ProcessRoute(Guid.NewGuid(), materialId, "M-IT-REF 工艺路线"));
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var ex = await Should.ThrowAsync<BusinessException>(
                async () => await _materialAppService.DeleteAsync(materialId));

            ex.Code.ShouldBe(MesDomainErrorCodes.Material.InUse);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var detail = await _materialAppService.GetAsync(materialId);
            detail.Code.ShouldBe("M-IT-REF");
        });
    }

    [Fact]
    public async Task Create_Should_Throw_DefaultWarehouseNotFound_When_Warehouse_Not_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var input = NewMaterial("M-IT-WH", "带默认仓物料");
            input.DefaultWarehouseId = Guid.NewGuid();

            var ex = await Should.ThrowAsync<BusinessException>(
                async () => await _materialAppService.CreateAsync(input));

            ex.Code.ShouldBe(MesDomainErrorCodes.Material.DefaultWarehouseNotFound);
        });
    }

    [Fact]
    public async Task GetList_Should_Throw_InvalidSorting_When_Sorting_Field_Not_Whitelisted()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ex = await Should.ThrowAsync<BusinessException>(
                async () => await _materialAppService.GetListAsync(new GetMaterialsInput { Sorting = "foo asc" }));

            // 回归清单 1.4.9：非法排序必须可定位到业务错误码，并在 HTTP 层带上原始 field 提示，
            // 不能被 ABP 统一改写成「您的请求无效！」。
            ex.Code.ShouldBe(MesDomainErrorCodes.Querying.InvalidSorting);
            ex.Data["field"].ShouldBe("foo");
        });
    }

    [Fact]
    public async Task GetList_Should_Sort_By_Whitelisted_Field()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _materialAppService.CreateAsync(NewMaterial("M-IT-SORT-B", "排序物料B"));
            await _materialAppService.CreateAsync(NewMaterial("M-IT-SORT-A", "排序物料A"));

            var asc = await _materialAppService.GetListAsync(new GetMaterialsInput
            {
                Sorting = "code asc",
                MaxResultCount = 100
            });

            var codes = asc.Items.Where(x => x.Code.StartsWith("M-IT-SORT-")).Select(x => x.Code).ToList();
            codes.ShouldBe(new[] { "M-IT-SORT-A", "M-IT-SORT-B" });

            var desc = await _materialAppService.GetListAsync(new GetMaterialsInput
            {
                Sorting = "code desc",
                MaxResultCount = 100
            });

            var descCodes = desc.Items.Where(x => x.Code.StartsWith("M-IT-SORT-")).Select(x => x.Code).ToList();
            descCodes.ShouldBe(new[] { "M-IT-SORT-B", "M-IT-SORT-A" });
        });
    }

    private static CreateUpdateMaterialDto NewMaterial(string code, string name) => new()
    {
        Code = code,
        Name = name,
        Unit = "件",
        Spec = "HT250",
        SafetyStockQty = 10m,
        IsActive = true
    };
}
