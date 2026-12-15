using System;
using System.Threading.Tasks;
using Mes.ProductionLines;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Mes.Workshops;

/// <summary>
/// 车间领域服务（M1-S2）。
/// 承担跨聚合业务规则：车间名称租户内唯一、删除前的产线引用检查。
/// </summary>
public class WorkshopManager : DomainService
{
    private readonly IRepository<Workshop, Guid> _workshopRepository;
    private readonly IRepository<ProductionLine, Guid> _productionLineRepository;

    public WorkshopManager(
        IRepository<Workshop, Guid> workshopRepository,
        IRepository<ProductionLine, Guid> productionLineRepository)
    {
        _workshopRepository = workshopRepository;
        _productionLineRepository = productionLineRepository;
    }

    /// <summary>新建车间。</summary>
    public virtual async Task<Workshop> CreateAsync(string name, string? location = null)
    {
        await CheckNameDuplicatedAsync(name);

        var workshop = new Workshop(GuidGenerator.Create(), name);
        workshop.SetLocation(location);

        return await _workshopRepository.InsertAsync(workshop);
    }

    /// <summary>校验车间名称在租户内唯一（ix_workshops_tenant_name 的领域层前置校验）。</summary>
    public virtual async Task CheckNameDuplicatedAsync(string name, Guid? excludeId = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessException(MesDomainErrorCodes.Workshop.NameRequired);
        }

        var normalizedName = name.Trim();
        var exists = await _workshopRepository.FindAsync(
            w => w.Name == normalizedName && (excludeId == null || w.Id != excludeId.Value)) != null;

        if (exists)
        {
            throw new BusinessException(MesDomainErrorCodes.Workshop.NameDuplicated)
                .WithData("name", normalizedName);
        }
    }

    /// <summary>修改车间名称，先校验唯一性。</summary>
    public virtual async Task RenameAsync(Workshop workshop, string name)
    {
        Check.NotNull(workshop, nameof(workshop));

        await CheckNameDuplicatedAsync(name, workshop.Id);
        workshop.ChangeName(name);
    }

    /// <summary>删除前校验：车间下存在产线时拒绝删除。</summary>
    public virtual async Task EnsureCanBeDeletedAsync(Workshop workshop)
    {
        Check.NotNull(workshop, nameof(workshop));

        var hasProductionLines = await _productionLineRepository.FindAsync(l => l.WorkshopId == workshop.Id) != null;
        if (hasProductionLines)
        {
            throw new BusinessException(MesDomainErrorCodes.Workshop.InUse)
                .WithData("name", workshop.Name);
        }
    }

    /// <summary>删除车间（先做引用校验）。</summary>
    public virtual async Task DeleteAsync(Workshop workshop)
    {
        await EnsureCanBeDeletedAsync(workshop);
        await _workshopRepository.DeleteAsync(workshop);
    }
}
