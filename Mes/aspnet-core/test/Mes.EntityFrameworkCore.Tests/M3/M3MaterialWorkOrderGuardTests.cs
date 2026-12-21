using System;
using System.Threading.Tasks;
using Mes.EntityFrameworkCore;
using Mes.Materials;
using Shouldly;
using Xunit;

namespace Mes.M3;

/// <summary>
/// M3-S2 回补用例（集成层）：物料删除链路中的「工单引用」谓词必须在真实 EF 查询下可翻译执行。
/// 该用例防止 M3-S2 新增的两条工单引用检查在运行期抛 LINQ 翻译异常（单元测试用仓储替身无法覆盖此风险）。
/// 基于 SQLite 内存库，走 MaterialAppService → MaterialManager → 仓储 全链路。
/// </summary>
[Collection(MesTestConsts.CollectionDefinitionName)]
public class M3MaterialWorkOrderGuardTests : MesEntityFrameworkCoreTestBase
{
    private readonly IMaterialAppService _materialAppService;

    public M3MaterialWorkOrderGuardTests()
    {
        _materialAppService = GetRequiredService<IMaterialAppService>();
    }

    [Fact]
    public async Task Delete_Should_Execute_WorkOrder_Reference_Checks_Without_Translation_Error()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var created = await _materialAppService.CreateAsync(new CreateUpdateMaterialDto
            {
                Code = "M3-IT-GUARD-001",
                Name = "工单引用校验物料",
                Unit = "件",
                Spec = "HT250",
                SafetyStockQty = 0m,
                IsActive = true
            });

            // 无工单引用时应正常删除；若工单引用谓词无法翻译，此处会抛 EF 翻译异常而非静默通过。
            await _materialAppService.DeleteAsync(created.Id);

            var list = await _materialAppService.GetListAsync(new GetMaterialsInput
            {
                Filter = "M3-IT-GUARD-001",
                MaxResultCount = 10
            });

            list.TotalCount.ShouldBe(0);
        });
    }
}
