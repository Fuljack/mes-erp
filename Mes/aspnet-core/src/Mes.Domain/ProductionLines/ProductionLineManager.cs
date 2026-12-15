using System;
using System.Threading.Tasks;
using Mes.Workshops;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Mes.ProductionLines;

/// <summary>
/// 产线领域服务（M1-S2）。
/// 承担车间-产线层级校验：产线必须归属一个真实存在的车间，
/// 且产线名称在同一车间内唯一（ix_production_lines_workshop_name 的领域层前置校验）。
/// </summary>
public class ProductionLineManager : DomainService
{
    private readonly IRepository<ProductionLine, Guid> _productionLineRepository;
    private readonly IRepository<Workshop, Guid> _workshopRepository;

    public ProductionLineManager(
        IRepository<ProductionLine, Guid> productionLineRepository,
        IRepository<Workshop, Guid> workshopRepository)
    {
        _productionLineRepository = productionLineRepository;
        _workshopRepository = workshopRepository;
    }

    /// <summary>
    /// 新建产线：先校验车间存在（M1-S2 车间-产线层级校验），再校验车间内名称唯一。
    /// </summary>
    public virtual async Task<ProductionLine> CreateAsync(string name, Guid workshopId)
    {
        await EnsureWorkshopExistsAsync(workshopId);
        await CheckNameDuplicatedAsync(workshopId, name);

        var productionLine = new ProductionLine(GuidGenerator.Create(), name, workshopId);
        return await _productionLineRepository.InsertAsync(productionLine);
    }

    /// <summary>校验产线所属车间存在。</summary>
    public virtual async Task EnsureWorkshopExistsAsync(Guid workshopId)
    {
        if (workshopId == Guid.Empty)
        {
            throw new BusinessException(MesDomainErrorCodes.ProductionLine.WorkshopRequired);
        }

        var exists = await _workshopRepository.FindAsync(w => w.Id == workshopId) != null;
        if (!exists)
        {
            throw new BusinessException(MesDomainErrorCodes.ProductionLine.WorkshopNotFound)
                .WithData("workshopId", workshopId);
        }
    }

    /// <summary>校验产线名称在指定车间内唯一。</summary>
    public virtual async Task CheckNameDuplicatedAsync(Guid workshopId, string name, Guid? excludeId = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessException(MesDomainErrorCodes.ProductionLine.NameRequired);
        }

        var normalizedName = name.Trim();
        var exists = await _productionLineRepository.FindAsync(
            l => l.WorkshopId == workshopId
                 && l.Name == normalizedName
                 && (excludeId == null || l.Id != excludeId.Value)) != null;

        if (exists)
        {
            throw new BusinessException(MesDomainErrorCodes.ProductionLine.NameDuplicated)
                .WithData("name", normalizedName);
        }
    }

    /// <summary>修改产线名称。</summary>
    public virtual async Task RenameAsync(ProductionLine productionLine, string name)
    {
        Check.NotNull(productionLine, nameof(productionLine));

        await CheckNameDuplicatedAsync(productionLine.WorkshopId, name, productionLine.Id);
        productionLine.ChangeName(name);
    }

    /// <summary>
    /// 调整产线所属车间：新车间必须存在，且名称在新车间内唯一。
    /// </summary>
    public virtual async Task ChangeWorkshopAsync(ProductionLine productionLine, Guid workshopId)
    {
        Check.NotNull(productionLine, nameof(productionLine));

        await EnsureWorkshopExistsAsync(workshopId);

        if (productionLine.WorkshopId != workshopId)
        {
            await CheckNameDuplicatedAsync(workshopId, productionLine.Name, productionLine.Id);
            productionLine.SetWorkshop(workshopId);
        }
    }

    /// <summary>
    /// 删除前的引用校验钩子（M1-S4 D11）。
    /// 当前 M1 可判定范围内产线无任何对外引用：产线字段 <c>workshopId</c> 是产线的归属方向（父级车间），
    /// 删除产线不会破坏车间数据；工单/报工对产线的引用属于 M3 未落地表，故此处不做也无法做校验。
    /// TODO(D11)：待 M3 落地后补工单/报工引用校验（工单表引用产线），届时在本方法内追加校验并抛业务错误码。
    /// </summary>
    public virtual Task EnsureCanBeDeletedAsync(ProductionLine productionLine)
    {
        Check.NotNull(productionLine, nameof(productionLine));

        // 待 M3 落地后补工单/报工引用校验；M1 阶段无可校验引用，直接放行。
        return Task.CompletedTask;
    }

    /// <summary>按车间列出产线（未选车间时返回空集合，对应需求文档 §10.3 产线下拉口径）。</summary>
    public virtual async Task<System.Collections.Generic.List<ProductionLine>> GetListByWorkshopAsync(Guid? workshopId)
    {
        if (!workshopId.HasValue || workshopId.Value == Guid.Empty)
        {
            return new System.Collections.Generic.List<ProductionLine>();
        }

        return await _productionLineRepository.GetListAsync(l => l.WorkshopId == workshopId.Value);
    }
}
