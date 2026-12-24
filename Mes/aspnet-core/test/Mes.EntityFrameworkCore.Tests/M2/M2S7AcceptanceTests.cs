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
/// M2-S7 模块验收测试。
/// 验收项 1：演示三层成品 BOM（控制器 → 外壳组件 / 电机总成 / 电路板）；外壳组件、电机总成、电路板各自再带一层子件。
/// 验收项 2：展开结果与手工计算用量逐项比对（含 lossRate 逐层累乘）。
/// 验收项 3：构造环形 BOM 返回业务错误且不崩溃（二级环、三级环、自引用）。
/// 基于 SQLite 内存库，走 Application → Domain → EF Core 全链路。
/// </summary>
[Collection(MesTestConsts.CollectionDefinitionName)]
public class M2S7AcceptanceTests : MesEntityFrameworkCoreTestBase
{
    private readonly IBomHeaderAppService _bomHeaderAppService;
    private readonly IBomLineAppService _bomLineAppService;
    private readonly IMaterialAppService _materialAppService;

    public M2S7AcceptanceTests()
    {
        _bomHeaderAppService = GetRequiredService<IBomHeaderAppService>();
        _bomLineAppService = GetRequiredService<IBomLineAppService>();
        _materialAppService = GetRequiredService<IMaterialAppService>();
    }

    /// <summary>
    /// 验收项 1 + 2：三层成品 BOM 展开结果与手工计算一致。
    /// 结构：
    ///   控制器 S7-P-CTRL（成品）
    ///     ├─ 外壳组件 S7-C-SHELL  qty 1  loss 0.02
    ///     │    ├─ 底板 S7-C-BASE  qty 1  loss 0
    ///     │    └─ 上盖 S7-C-COVER qty 1  loss 0.05
    ///     ├─ 电机总成 S7-C-MOTOR  qty 1  loss 0.01
    ///     │    ├─ 定子 S7-C-STATOR qty 1 loss 0.01
    ///     │    └─ 转子 S7-C-ROTOR  qty 1 loss 0
    ///     └─ 电路板 S7-C-PCB     qty 2  loss 0.03
    ///          └─ 芯片 S7-C-CHIP   qty 3  loss 0.1
    /// </summary>
    [Fact]
    public async Task Acceptance_ThreeLevel_Bom_Should_Expand_And_Match_Manual_Calculation()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var ctrl = await NewMaterialAsync("S7-P-CTRL", "成品控制器");
            var shell = await NewMaterialAsync("S7-C-SHELL", "外壳组件");
            var motor = await NewMaterialAsync("S7-C-MOTOR", "电机总成");
            var pcb = await NewMaterialAsync("S7-C-PCB", "电路板");
            var basePlate = await NewMaterialAsync("S7-C-BASE", "底板");
            var cover = await NewMaterialAsync("S7-C-COVER", "上盖");
            var stator = await NewMaterialAsync("S7-C-STATOR", "定子");
            var rotor = await NewMaterialAsync("S7-C-ROTOR", "转子");
            var chip = await NewMaterialAsync("S7-C-CHIP", "芯片");

            // 第三层：各组件自身的 BOM（先审批，供上层展开时取生效版本）
            await CreateApprovedBomAsync(shell.Id, (basePlate.Id, 1m, 0m), (cover.Id, 1m, 0.05m));
            await CreateApprovedBomAsync(motor.Id, (stator.Id, 1m, 0.01m), (rotor.Id, 1m, 0m));
            await CreateApprovedBomAsync(pcb.Id, (chip.Id, 3m, 0.1m));

            // 顶层：成品控制器
            var ctrlBom = await CreateApprovedBomAsync(ctrl.Id,
                (shell.Id, 1m, 0.02m),
                (motor.Id, 1m, 0.01m),
                (pcb.Id, 2m, 0.03m));

            var result = await _bomHeaderAppService.ExpandAsync(ctrlBom.Id, new ExpandBomHeaderInput
            {
                IncludeLossRate = true
            });

            // 结构断言：三层（根 + L1 + L2），9 个物料不重复，未触发深度截断
            result.RootMaterialCode.ShouldBe("S7-P-CTRL");
            result.ReachedLevel.ShouldBe(2);
            result.MaxLevelReached.ShouldBeFalse();
            // L1 三项 + L2 五项 = 8 个明细行，均不重复
            result.Items.Count.ShouldBe(8);
            result.Items.Select(x => x.MaterialCode).Distinct().Count().ShouldBe(8);

            // 手工计算（includeLossRate=true，逐层累乘）
            // L1: 外壳 = 1 × 1.02 = 1.02
            //     电机 = 1 × 1.01 = 1.01
            //     电路板 = 2 × 1.03 = 2.06
            // L2: 底板 = 1.02 × 1 × 1.00 = 1.02
            //     上盖 = 1.02 × 1 × 1.05 = 1.071
            //     定子 = 1.01 × 1 × 1.01 = 1.0201
            //     转子 = 1.01 × 1 × 1.00 = 1.01
            //     芯片 = 2.06 × 3 × 1.10 = 6.798
            var expected = new Dictionary<string, (decimal Usage, int Level)>
            {
                ["S7-C-SHELL"] = (1.02m, 1),
                ["S7-C-MOTOR"] = (1.01m, 1),
                ["S7-C-PCB"] = (2.06m, 1),
                ["S7-C-BASE"] = (1.02m, 2),
                ["S7-C-COVER"] = (1.071m, 2),
                ["S7-C-STATOR"] = (1.0201m, 2),
                ["S7-C-ROTOR"] = (1.01m, 2),
                ["S7-C-CHIP"] = (6.798m, 2)
            };

            foreach (var item in result.Items)
            {
                if (item.MaterialCode is null || !expected.TryGetValue(item.MaterialCode, out var exp))
                {
                    continue; // 根物料自身可能出现在 items 中，单独放行
                }

                item.TotalUsage.ShouldBe(exp.Usage, $"{item.MaterialCode} 用量与手算不一致");
                item.Level.ShouldBe(exp.Level, $"{item.MaterialCode} 层级与手算不一致");
            }

            foreach (var code in expected.Keys)
            {
                result.Items.ShouldContain(x => x.MaterialCode == code, $"{code} 未出现在展开结果中");
            }

            // 不含损耗模式：应当只按数量累乘，不乘 lossRate
            var withoutLoss = await _bomHeaderAppService.ExpandAsync(ctrlBom.Id, new ExpandBomHeaderInput
            {
                IncludeLossRate = false
            });
            withoutLoss.Items.Single(x => x.MaterialCode == "S7-C-SHELL").TotalUsage.ShouldBe(1m);
            withoutLoss.Items.Single(x => x.MaterialCode == "S7-C-PCB").TotalUsage.ShouldBe(2m);
            withoutLoss.Items.Single(x => x.MaterialCode == "S7-C-CHIP").TotalUsage.ShouldBe(6m);
            withoutLoss.Items.Single(x => x.MaterialCode == "S7-C-COVER").TotalUsage.ShouldBe(1m);
        });
    }

    /// <summary>
    /// 验收项 3（二级环）：A → B，再给 B 建引用 A 的 BOM，应抛 CircularReference 业务异常且进程不崩溃。
    /// </summary>
    [Fact]
    public async Task Acceptance_TwoLevel_Circular_Bom_Should_Throw_Business_Error_Without_Crash()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var a = await NewMaterialAsync("S7-CYC-A", "环形件A");
            var b = await NewMaterialAsync("S7-CYC-B", "环形件B");

            await CreateApprovedBomAsync(a.Id, (b.Id, 1m, 0m));

            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await CreateApprovedBomAsync(b.Id, (a.Id, 1m, 0m)));

            ex.Code.ShouldBe(MesDomainErrorCodes.Bom.CircularReference);
        });
    }

    /// <summary>
    /// 验收项 3（三级环）：A → B → C，再让 C 指向 A，应抛 CircularReference。
    /// </summary>
    [Fact]
    public async Task Acceptance_ThreeLevel_Circular_Bom_Should_Throw_Business_Error()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var a = await NewMaterialAsync("S7-CYC3-A", "环形件A3");
            var b = await NewMaterialAsync("S7-CYC3-B", "环形件B3");
            var c = await NewMaterialAsync("S7-CYC3-C", "环形件C3");

            await CreateApprovedBomAsync(a.Id, (b.Id, 1m, 0m));
            await CreateApprovedBomAsync(b.Id, (c.Id, 1m, 0m));

            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await CreateApprovedBomAsync(c.Id, (a.Id, 1m, 0m)));

            ex.Code.ShouldBe(MesDomainErrorCodes.Bom.CircularReference);
        });
    }

    /// <summary>
    /// 验收项 3（自引用）：成品直接包含自身，应抛 SelfReference。
    /// </summary>
    [Fact]
    public async Task Acceptance_Self_Reference_Bom_Should_Throw_Business_Error()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var self = await NewMaterialAsync("S7-SELF-M", "自引用件");

            var ex = await Should.ThrowAsync<BusinessException>(async () =>
                await CreateApprovedBomAsync(self.Id, (self.Id, 1m, 0m)));

            ex.Code.ShouldBe(MesDomainErrorCodes.Bom.SelfReference);
        });
    }

    private async Task<MaterialDto> NewMaterialAsync(string code, string name)
    {
        return await _materialAppService.CreateAsync(new CreateUpdateMaterialDto
        {
            Code = code,
            Name = name,
            Unit = "件",
            Spec = "S7-ACCEPT",
            SafetyStockQty = 0m,
            IsActive = true
        });
    }

    private async Task<BomHeaderDto> CreateApprovedBomAsync(Guid productMaterialId, params (Guid ChildId, decimal Quantity, decimal LossRate)[] lines)
    {
        var header = await _bomHeaderAppService.CreateAsync(new CreateUpdateBomHeaderDto
        {
            ProductMaterialId = productMaterialId,
            VersionNo = "V1.0",
            EffectiveDate = System.DateTime.Today
        });

        await _bomLineAppService.CreateBatchAsync(header.Id, new CreateBomLinesDto
        {
            Items = lines.Select(l => new CreateBomLineDto
            {
                ChildMaterialId = l.ChildId,
                Quantity = l.Quantity,
                LossRate = l.LossRate,
                BomLevel = 1
            }).ToList()
        });

        await _bomHeaderAppService.SubmitAsync(header.Id);
        return await _bomHeaderAppService.ApproveAsync(header.Id);
    }
}
