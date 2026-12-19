using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.EntityFrameworkCore;
using Mes.Materials;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Mes.M2;

/// <summary>
/// M2-S3 集成测试：BOM 头 CRUD + 明细批量维护 + 状态流转 + 展开服务。
/// 基于 SQLite 内存库（真实 EF Core 映射与 ABP 多租户过滤器），走
/// BomHeaderAppService / BomLineAppService → BomManager → BomHeader 聚合 → BomExpansionService 全链路。
/// 覆盖测试策略 T-BOM-07（按头 id 展开不校验生效状态，Draft 可试算）与
/// T-BOM-08（非草稿状态拒绝修改，提示需新开版本）。
/// </summary>
[Collection(MesTestConsts.CollectionDefinitionName)]
public class M2BomAppServiceIntegrationTests : MesEntityFrameworkCoreTestBase
{
    private readonly IBomHeaderAppService _bomHeaderAppService;
    private readonly IBomLineAppService _bomLineAppService;
    private readonly IMaterialAppService _materialAppService;

    public M2BomAppServiceIntegrationTests()
    {
        _bomHeaderAppService = GetRequiredService<IBomHeaderAppService>();
        _bomLineAppService = GetRequiredService<IBomLineAppService>();
        _materialAppService = GetRequiredService<IMaterialAppService>();
    }

    [Fact]
    public async Task Create_And_Get_Should_Return_Header_With_Product_Material_Info()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M2IT-P-CREATE", "成品控制器");

            var created = await _bomHeaderAppService.CreateAsync(new CreateUpdateBomHeaderDto
            {
                ProductMaterialId = product.Id,
                VersionNo = "V1.0"
            });

            created.Id.ShouldNotBe(Guid.Empty);
            created.VersionNo.ShouldBe("V1.0");
            created.Status.ShouldBe(DocumentStatus.Draft);
            created.ProductMaterialCode.ShouldBe("M2IT-P-CREATE");
            created.ProductMaterialName.ShouldBe("成品控制器");

            var detail = await _bomHeaderAppService.GetAsync(created.Id);
            detail.Id.ShouldBe(created.Id);
            detail.LineCount.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Create_Should_Throw_VersionDuplicated_When_Same_Product_Same_Version()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M2IT-P-DUP", "成品控制器");

            await _bomHeaderAppService.CreateAsync(new CreateUpdateBomHeaderDto
            {
                ProductMaterialId = product.Id,
                VersionNo = "V1.0"
            });

            var ex = await Should.ThrowAsync<BusinessException>(
                async () => await _bomHeaderAppService.CreateAsync(new CreateUpdateBomHeaderDto
                {
                    ProductMaterialId = product.Id,
                    VersionNo = "V1.0"
                }));

            ex.Code.ShouldBe(MesDomainErrorCodes.Bom.VersionDuplicated);
        });
    }

    [Fact]
    public async Task CreateBatch_Lines_Should_Persist_And_Update_LineCount()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M2IT-P-BATCH", "成品控制器");
            var child1 = await NewMaterialAsync("M2IT-C1", "外壳组件");
            var child2 = await NewMaterialAsync("M2IT-C2", "电机总成");

            var header = await _bomHeaderAppService.CreateAsync(new CreateUpdateBomHeaderDto
            {
                ProductMaterialId = product.Id,
                VersionNo = "V1.0"
            });

            var lines = await _bomLineAppService.CreateBatchAsync(header.Id, new CreateBomLinesDto
            {
                Items = new List<CreateBomLineDto>
                {
                    new() { ChildMaterialId = child1.Id, Quantity = 1m, LossRate = 0m, BomLevel = 1 },
                    new() { ChildMaterialId = child2.Id, Quantity = 2m, LossRate = 0.05m, BomLevel = 1 }
                }
            });

            lines.Count.ShouldBe(2);
            lines.Single(x => x.ChildMaterialId == child2.Id).ChildMaterialCode.ShouldBe("M2IT-C2");
            lines.Single(x => x.ChildMaterialId == child2.Id).Quantity.ShouldBe(2m);

            var detail = await _bomHeaderAppService.GetAsync(header.Id);
            detail.LineCount.ShouldBe(2);
            detail.Lines.Count.ShouldBe(2);
            detail.Lines.Any(x => x.ChildMaterialName == null).ShouldBeFalse();

            var list = await _bomHeaderAppService.GetListAsync(new GetBomHeadersInput { ProductMaterialId = product.Id });
            list.TotalCount.ShouldBe(1);
            list.Items.Single().LineCount.ShouldBe(2);
        });
    }

    [Fact]
    public async Task Submit_Approve_Should_Transition_Status_And_Then_Reject_Editing()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M2IT-P-APPROVE", "成品控制器");
            var child = await NewMaterialAsync("M2IT-C-APPROVE", "外壳组件");

            var header = await CreateHeaderWithSingleLineAsync(product.Id, child.Id, "V1.0");

            var submitted = await _bomHeaderAppService.SubmitAsync(header.Id);
            submitted.Status.ShouldBe(DocumentStatus.PendingApproval);

            var approved = await _bomHeaderAppService.ApproveAsync(header.Id);
            approved.Status.ShouldBe(DocumentStatus.Approved);

            // T-BOM-08：已生效版本拒绝修改，提示需新开版本
            var updateEx = await Should.ThrowAsync<BusinessException>(
                async () => await _bomHeaderAppService.UpdateAsync(header.Id, new CreateUpdateBomHeaderDto
                {
                    ProductMaterialId = product.Id,
                    VersionNo = "V1.1"
                }));
            updateEx.Code.ShouldBe(MesDomainErrorCodes.Bom.NotEditable);

            var addLineEx = await Should.ThrowAsync<BusinessException>(
                async () => await _bomLineAppService.CreateAsync(header.Id, new CreateBomLineDto
                {
                    ChildMaterialId = child.Id,
                    Quantity = 1m,
                    BomLevel = 1
                }));
            addLineEx.Code.ShouldBe(MesDomainErrorCodes.Bom.NotEditable);

            var updateLineEx = await Should.ThrowAsync<BusinessException>(
                async () => await _bomLineAppService.UpdateAsync(header.Id, approved.Lines.Single().Id, new UpdateBomLineDto
                {
                    Quantity = 5m,
                    BomLevel = 1
                }));
            updateLineEx.Code.ShouldBe(MesDomainErrorCodes.Bom.NotEditable);
        });
    }

    [Fact]
    public async Task Approve_Should_Throw_ApprovedVersionConflict_When_Another_Approved_Exists()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M2IT-P-CONFLICT", "成品控制器");
            var child = await NewMaterialAsync("M2IT-C-CONFLICT", "外壳组件");

            var first = await CreateHeaderWithSingleLineAsync(product.Id, child.Id, "V1.0");
            await _bomHeaderAppService.SubmitAsync(first.Id);
            await _bomHeaderAppService.ApproveAsync(first.Id);

            var second = await CreateHeaderWithSingleLineAsync(product.Id, child.Id, "V2.0");
            await _bomHeaderAppService.SubmitAsync(second.Id);

            var ex = await Should.ThrowAsync<BusinessException>(
                async () => await _bomHeaderAppService.ApproveAsync(second.Id));

            ex.Code.ShouldBe(MesDomainErrorCodes.Bom.ApprovedVersionConflict);
        });
    }

    [Fact]
    public async Task Expand_Draft_Header_Should_Work_And_Not_Drill_Into_Draft_Child()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M2IT-P-EXPAND", "成品控制器");
            var child = await NewMaterialAsync("M2IT-C-EXPAND", "外壳组件");
            var grandChild = await NewMaterialAsync("M2IT-G-EXPAND", "电路板");

            // 子件 B 的 BOM 仍为 Draft：展开时不得下钻
            var childHeader = await CreateHeaderWithSingleLineAsync(child.Id, grandChild.Id, "V1.0");

            var rootHeader = await CreateHeaderWithSingleLineAsync(product.Id, child.Id, "V1.0");

            // T-BOM-07：按头 id 展开不校验生效状态，Draft 头允许试算
            var result = await _bomHeaderAppService.ExpandAsync(rootHeader.Id, new ExpandBomHeaderInput());

            result.RootHeaderId.ShouldBe(rootHeader.Id);
            result.RootMaterialCode.ShouldBe("M2IT-P-EXPAND");
            result.MaxLevel.ShouldBe(BomManager.DefaultMaxLevel);
            result.MaxLevelReached.ShouldBeFalse();
            result.ReachedLevel.ShouldBe(1);

            result.Items.Count.ShouldBe(1);
            result.Items[0].MaterialId.ShouldBe(child.Id);
            result.Items[0].Level.ShouldBe(1);
            result.Items[0].TotalUsage.ShouldBe(1m);
            result.Items[0].MaterialCode.ShouldBe("M2IT-C-EXPAND");

            // 子件头存在但未生效，仅作占位，避免误用
            childHeader.Status.ShouldBe(DocumentStatus.Draft);
        });
    }

    [Fact]
    public async Task Expand_Should_Drill_Into_Approved_Child_And_Accumulate_Loss_Rate()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M2IT-P-DRILL", "成品控制器");
            var child = await NewMaterialAsync("M2IT-C-DRILL", "外壳组件");
            var grandChild = await NewMaterialAsync("M2IT-G-DRILL", "电路板");

            // 子件 B 的 BOM 审批生效（不设生效日期即为立即生效）
            var childHeader = await _bomHeaderAppService.CreateAsync(new CreateUpdateBomHeaderDto
            {
                ProductMaterialId = child.Id,
                VersionNo = "V1.0"
            });
            await _bomLineAppService.CreateAsync(childHeader.Id, new CreateBomLineDto
            {
                ChildMaterialId = grandChild.Id,
                Quantity = 1m,
                LossRate = 0m,
                BomLevel = 1
            });
            await _bomHeaderAppService.SubmitAsync(childHeader.Id);
            await _bomHeaderAppService.ApproveAsync(childHeader.Id);

            // 根：成品 A ← B 用量 2、损耗率 5%
            var rootHeader = await _bomHeaderAppService.CreateAsync(new CreateUpdateBomHeaderDto
            {
                ProductMaterialId = product.Id,
                VersionNo = "V1.0"
            });
            await _bomLineAppService.CreateAsync(rootHeader.Id, new CreateBomLineDto
            {
                ChildMaterialId = child.Id,
                Quantity = 2m,
                LossRate = 0.05m,
                BomLevel = 1
            });

            var result = await _bomHeaderAppService.ExpandAsync(rootHeader.Id, new ExpandBomHeaderInput
            {
                MaxLevel = 10,
                IncludeLossRate = true
            });

            result.ReachedLevel.ShouldBe(2);
            result.MaxLevelReached.ShouldBeFalse();

            var childNode = result.Items.Single(x => x.MaterialId == child.Id);
            childNode.Level.ShouldBe(1);
            childNode.TotalUsage.ShouldBe(2.1m);

            var grandChildNode = result.Items.Single(x => x.MaterialId == grandChild.Id);
            grandChildNode.Level.ShouldBe(2);
            grandChildNode.TotalUsage.ShouldBe(2.1m);
            grandChildNode.Unit.ShouldBe("件");

            // 不含损耗口径：B = 2，C = 2
            var plain = await _bomHeaderAppService.ExpandAsync(rootHeader.Id, new ExpandBomHeaderInput
            {
                IncludeLossRate = false
            });
            plain.Items.Single(x => x.MaterialId == child.Id).TotalUsage.ShouldBe(2m);
            plain.Items.Single(x => x.MaterialId == grandChild.Id).TotalUsage.ShouldBe(2m);
        });
    }

    [Fact]
    public async Task Expand_Should_Throw_MaxLevelInvalid_When_MaxLevel_Out_Of_Range()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M2IT-P-MAX", "成品控制器");
            var child = await NewMaterialAsync("M2IT-C-MAX", "外壳组件");

            var header = await CreateHeaderWithSingleLineAsync(product.Id, child.Id, "V1.0");

            var ex = await Should.ThrowAsync<BusinessException>(
                async () => await _bomHeaderAppService.ExpandAsync(header.Id, new ExpandBomHeaderInput
                {
                    MaxLevel = BomManager.MaxLevelHardLimit + 1
                }));

            ex.Code.ShouldBe(MesDomainErrorCodes.Bom.MaxLevelInvalid);
        });
    }

    [Fact]
    public async Task Delete_Draft_Header_Should_Remove_Header_And_Lines()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M2IT-P-DELETE", "成品控制器");
            var child = await NewMaterialAsync("M2IT-C-DELETE", "外壳组件");

            var header = await CreateHeaderWithSingleLineAsync(product.Id, child.Id, "V1.0");
            await _bomHeaderAppService.DeleteAsync(header.Id);

            var list = await _bomHeaderAppService.GetListAsync(new GetBomHeadersInput { ProductMaterialId = product.Id });
            list.TotalCount.ShouldBe(0);
        });
    }

    /// <summary>
    /// 回归：明细必须跨工作单元从数据库重新装入聚合。
    /// 之前 includeDetails 未真正 Include app_bom_lines，同一工作单元内的内存聚合掩盖了问题，
    /// 导致 Host 运行时 GET 明细为空、PUT/DELETE/submit 全部报"明细不存在"或"至少需要一条明细"。
    /// </summary>
    [Fact]
    public async Task Get_Should_Reload_Lines_From_Database_In_New_UnitOfWork()
    {
        var headerId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M2IT-P-RELOAD", "成品控制器");
            var child = await NewMaterialAsync("M2IT-C-RELOAD", "外壳组件");

            var header = await CreateHeaderWithSingleLineAsync(product.Id, child.Id, "V1.0");
            headerId = header.Id;
            header.LineCount.ShouldBe(1);
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var reloaded = await _bomHeaderAppService.GetAsync(headerId);
            reloaded.LineCount.ShouldBe(1);
            reloaded.Lines.Count.ShouldBe(1);

            var lines = await _bomLineAppService.GetListAsync(headerId);
            lines.Count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task Update_And_Delete_Line_Should_Throw_LineNotFound_When_Line_Missing()
    {
        var missingLineId = Guid.NewGuid();
        var headerId = Guid.Empty;

        await WithUnitOfWorkAsync(async () =>
        {
            var product = await NewMaterialAsync("M2IT-P-LN404", "成品控制器");
            var child = await NewMaterialAsync("M2IT-C-LN404", "外壳组件");

            var header = await CreateHeaderWithSingleLineAsync(product.Id, child.Id, "V1.0");
            headerId = header.Id;
        });

        await WithUnitOfWorkAsync(async () =>
        {
            var updateException = await Should.ThrowAsync<BusinessException>(() =>
                _bomLineAppService.UpdateAsync(
                    headerId,
                    missingLineId,
                    new UpdateBomLineDto { Quantity = 1, LossRate = 0, BomLevel = 1 }));
            updateException.Code.ShouldBe(MesDomainErrorCodes.Bom.LineNotFound);

            var deleteException = await Should.ThrowAsync<BusinessException>(() =>
                _bomLineAppService.DeleteAsync(headerId, missingLineId));
            deleteException.Code.ShouldBe(MesDomainErrorCodes.Bom.LineNotFound);
        });
    }

    private async Task<MaterialDto> NewMaterialAsync(string code, string name)
    {
        return await _materialAppService.CreateAsync(new CreateUpdateMaterialDto
        {
            Code = code,
            Name = name,
            Unit = "件",
            Spec = "HT250",
            SafetyStockQty = 0m,
            IsActive = true
        });
    }

    private async Task<BomHeaderDto> CreateHeaderWithSingleLineAsync(Guid productMaterialId, Guid childMaterialId, string versionNo)
    {
        var header = await _bomHeaderAppService.CreateAsync(new CreateUpdateBomHeaderDto
        {
            ProductMaterialId = productMaterialId,
            VersionNo = versionNo
        });

        await _bomLineAppService.CreateAsync(header.Id, new CreateBomLineDto
        {
            ChildMaterialId = childMaterialId,
            Quantity = 1m,
            LossRate = 0m,
            BomLevel = 1
        });

        return await _bomHeaderAppService.GetAsync(header.Id);
    }
}
