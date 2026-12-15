using System;
using System.Threading.Tasks;
using Mes.Materials;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Mes.ProcessRoutes;

/// <summary>
/// 工艺路线领域服务（M1-S2）。
/// 承担跨聚合业务规则：工艺路线必须绑定真实存在的产品物料，
/// 路线名称在租户内唯一。工序序号唯一性在聚合内部校验。
/// </summary>
public class ProcessRouteManager : DomainService
{
    private readonly IRepository<ProcessRoute, Guid> _processRouteRepository;
    private readonly IRepository<Material, Guid> _materialRepository;

    public ProcessRouteManager(
        IRepository<ProcessRoute, Guid> processRouteRepository,
        IRepository<Material, Guid> materialRepository)
    {
        _processRouteRepository = processRouteRepository;
        _materialRepository = materialRepository;
    }

    /// <summary>
    /// 新建工艺路线：产品物料必填且必须存在（M1-S2 工艺路线产品关联约束）。
    /// </summary>
    public virtual async Task<ProcessRoute> CreateAsync(Guid productMaterialId, string name, string? description = null)
    {
        await EnsureProductMaterialExistsAsync(productMaterialId);
        await CheckNameDuplicatedAsync(name);

        var route = new ProcessRoute(GuidGenerator.Create(), productMaterialId, name);
        route.SetDescription(description);

        return await _processRouteRepository.InsertAsync(route);
    }

    /// <summary>校验绑定的产品物料存在。</summary>
    public virtual async Task EnsureProductMaterialExistsAsync(Guid productMaterialId)
    {
        if (productMaterialId == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessRoute.ProductMaterialRequired);
        }

        var exists = await _materialRepository.FindAsync(m => m.Id == productMaterialId) != null;
        if (!exists)
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessRoute.ProductMaterialNotFound)
                .WithData("productMaterialId", productMaterialId);
        }
    }

    /// <summary>校验工艺路线名称在租户内唯一。</summary>
    public virtual async Task CheckNameDuplicatedAsync(string name, Guid? excludeId = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessRoute.NameRequired);
        }

        var normalizedName = name.Trim();
        var exists = await _processRouteRepository.FindAsync(
            r => r.Name == normalizedName && (excludeId == null || r.Id != excludeId.Value)) != null;

        if (exists)
        {
            throw new BusinessException(MesDomainErrorCodes.ProcessRoute.NameDuplicated)
                .WithData("name", normalizedName);
        }
    }

    /// <summary>变更路线绑定的产品物料，物料必须存在。</summary>
    public virtual async Task ChangeProductMaterialAsync(ProcessRoute route, Guid productMaterialId)
    {
        Check.NotNull(route, nameof(route));

        await EnsureProductMaterialExistsAsync(productMaterialId);
        route.SetProductMaterial(productMaterialId);
    }

    /// <summary>改名，先校验唯一性。</summary>
    public virtual async Task RenameAsync(ProcessRoute route, string name)
    {
        Check.NotNull(route, nameof(route));

        await CheckNameDuplicatedAsync(name, route.Id);
        route.ChangeName(name);
    }

    /// <summary>
    /// 新增工序（M1-S4 D15 口径）：客户端可传入 <paramref name="sequenceNo"/>，
    /// 传入时直接采用并由聚合校验路线内唯一（重复抛 Mes:ProcessStep:SequenceDuplicated）；
    /// 未传入时取当前最大序号 +1（空路线从 1 开始）。
    /// </summary>
    public virtual ProcessStep AddStep(ProcessRoute route, string stepName, decimal? standardHours = null, int? sequenceNo = null)
    {
        Check.NotNull(route, nameof(route));

        var targetSequenceNo = sequenceNo ?? GetNextSequenceNo(route);
        return route.AddStep(GuidGenerator.Create(), targetSequenceNo, stepName, standardHours);
    }

    /// <summary>计算下一个可用工序序号（当前最大序号 + 1，空路线从 1 开始）。</summary>
    public virtual int GetNextSequenceNo(ProcessRoute route)
    {
        Check.NotNull(route, nameof(route));

        var steps = route.GetOrderedSteps();
        return steps.Count == 0 ? 1 : steps[steps.Count - 1].SequenceNo + 1;
    }

    /// <summary>
    /// 删除前的引用校验钩子（M1-S4 D11）。
    /// 当前 M1 可判定范围内工艺路线无任何对外引用：BOM(M2) 不引用路线，工单(M3) 才引用路线，
    /// 工单表尚未落地，故此处不做也无法做校验；删除路线会连带删除其聚合内工序（级联），属于既有口径。
    /// TODO(D11)：待 M3 落地后补工单引用校验（工单表引用工艺路线），届时在本方法内追加校验并抛业务错误码。
    /// </summary>
    public virtual Task EnsureCanBeDeletedAsync(ProcessRoute route)
    {
        Check.NotNull(route, nameof(route));

        // 待 M3 落地后补工单引用校验；M1 阶段无可校验引用，直接放行。
        return Task.CompletedTask;
    }
}
