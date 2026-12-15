using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;
using Mes.Common;
using Mes.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Mes.ProductionLines;

/// <summary>
/// 产线应用服务（API规范.md §8.1 产线接口）。
/// 车间存在性、车间内名称唯一性由 <see cref="ProductionLineManager"/> 承担。
/// </summary>
[Authorize(MesPermissions.ProductionLines.Default)]
public class ProductionLineAppService : MesAppService, IProductionLineAppService
{
    private readonly IRepository<ProductionLine, Guid> _productionLineRepository;
    private readonly ProductionLineManager _productionLineManager;
    private readonly MesApplicationMappers _mappers;

    public ProductionLineAppService(
        IRepository<ProductionLine, Guid> productionLineRepository,
        ProductionLineManager productionLineManager,
        MesApplicationMappers mappers)
    {
        _productionLineRepository = productionLineRepository;
        _productionLineManager = productionLineManager;
        _mappers = mappers;
    }

    /// <inheritdoc />
    public async Task<PagedResultDto<ProductionLineDto>> GetListAsync(GetProductionLinesInput input)
    {
        var query = await _productionLineRepository.GetQueryableAsync();

        var filter = MesQuerying.NormalizeFilter(input.Filter);
        if (filter != null)
        {
            query = query.Where(x => x.Name.ToLower().Contains(filter));
        }

        if (input.WorkshopId.HasValue)
        {
            query = query.Where(x => x.WorkshopId == input.WorkshopId.Value);
        }

        var totalCount = await AsyncExecuter.CountAsync(query);
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);

        var items = await AsyncExecuter.ToListAsync(
            Sort(query, input.Sorting).Skip(skipCount).Take(maxResultCount));

        return new PagedResultDto<ProductionLineDto>(
            totalCount,
            items.Select(_mappers.MapToProductionLineDto).ToList());
    }

    /// <inheritdoc />
    public async Task<ProductionLineDto> GetAsync(Guid id)
    {
        var productionLine = await _productionLineRepository.GetAsync(id);
        return _mappers.MapToProductionLineDto(productionLine);
    }

    /// <inheritdoc />
    [ProducesResponseType(typeof(ProductionLineDto), StatusCodes.Status201Created)]
    [Authorize(MesPermissions.ProductionLines.Manage)]
    public async Task<ProductionLineDto> CreateAsync(CreateUpdateProductionLineDto input)
    {
        var productionLine = await _productionLineManager.CreateAsync(input.Name, input.WorkshopId);
        return _mappers.MapToProductionLineDto(productionLine);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.ProductionLines.Manage)]
    public async Task<ProductionLineDto> UpdateAsync(Guid id, CreateUpdateProductionLineDto input)
    {
        var productionLine = await _productionLineRepository.GetAsync(id);

        if (!string.Equals(productionLine.Name, input.Name, StringComparison.Ordinal))
        {
            await _productionLineManager.RenameAsync(productionLine, input.Name);
        }

        if (productionLine.WorkshopId != input.WorkshopId)
        {
            await _productionLineManager.ChangeWorkshopAsync(productionLine, input.WorkshopId);
        }

        await _productionLineRepository.UpdateAsync(productionLine);

        return _mappers.MapToProductionLineDto(productionLine);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.ProductionLines.Manage)]
    public async Task DeleteAsync(Guid id)
    {
        var productionLine = await _productionLineRepository.GetAsync(id);

        // D11：删除链路的引用校验钩子（当前无真实引用可校验，原因为工单表未落地，见 ProductionLineManager 注释）。
        await _productionLineManager.EnsureCanBeDeletedAsync(productionLine);

        await _productionLineRepository.DeleteAsync(productionLine);
    }

    private static IOrderedQueryable<ProductionLine> Sort(IQueryable<ProductionLine> query, string? sorting)
    {
        IOrderedQueryable<ProductionLine>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "name" => query.ApplyOrder(ordered, x => x.Name, descending),
                "workshopid" => query.ApplyOrder(ordered, x => x.WorkshopId, descending),
                "creationtime" => query.ApplyOrder(ordered, x => x.CreationTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.OrderBy(x => x.Name);
    }
}
