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

namespace Mes.Workshops;

/// <summary>
/// 车间应用服务（API规范.md §8.1 车间接口）。
/// 名称唯一性与删除引用校验统一由 <see cref="WorkshopManager"/> 承担。
/// </summary>
[Authorize(MesPermissions.Workshops.Default)]
public class WorkshopAppService : MesAppService, IWorkshopAppService
{
    private readonly IRepository<Workshop, Guid> _workshopRepository;
    private readonly WorkshopManager _workshopManager;
    private readonly MesApplicationMappers _mappers;

    public WorkshopAppService(
        IRepository<Workshop, Guid> workshopRepository,
        WorkshopManager workshopManager,
        MesApplicationMappers mappers)
    {
        _workshopRepository = workshopRepository;
        _workshopManager = workshopManager;
        _mappers = mappers;
    }

    /// <inheritdoc />
    public async Task<PagedResultDto<WorkshopDto>> GetListAsync(GetWorkshopsInput input)
    {
        var query = await _workshopRepository.GetQueryableAsync();

        var filter = MesQuerying.NormalizeFilter(input.Filter);
        if (filter != null)
        {
            query = query.Where(x => x.Name.ToLower().Contains(filter));
        }

        var totalCount = await AsyncExecuter.CountAsync(query);
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);

        var items = await AsyncExecuter.ToListAsync(
            Sort(query, input.Sorting).Skip(skipCount).Take(maxResultCount));

        return new PagedResultDto<WorkshopDto>(
            totalCount,
            items.Select(_mappers.MapToWorkshopDto).ToList());
    }

    /// <inheritdoc />
    public async Task<WorkshopDto> GetAsync(Guid id)
    {
        var workshop = await _workshopRepository.GetAsync(id);
        return _mappers.MapToWorkshopDto(workshop);
    }

    /// <inheritdoc />
    [ProducesResponseType(typeof(WorkshopDto), StatusCodes.Status201Created)]
    [Authorize(MesPermissions.Workshops.Manage)]
    public async Task<WorkshopDto> CreateAsync(CreateUpdateWorkshopDto input)
    {
        var workshop = await _workshopManager.CreateAsync(input.Name, input.Location);
        return _mappers.MapToWorkshopDto(workshop);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Workshops.Manage)]
    public async Task<WorkshopDto> UpdateAsync(Guid id, CreateUpdateWorkshopDto input)
    {
        var workshop = await _workshopRepository.GetAsync(id);

        if (!string.Equals(workshop.Name, input.Name, StringComparison.Ordinal))
        {
            await _workshopManager.RenameAsync(workshop, input.Name);
        }

        if (!string.Equals(workshop.Location, input.Location, StringComparison.Ordinal))
        {
            workshop.SetLocation(input.Location);
        }

        await _workshopRepository.UpdateAsync(workshop);

        return _mappers.MapToWorkshopDto(workshop);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Workshops.Manage)]
    public async Task DeleteAsync(Guid id)
    {
        var workshop = await _workshopRepository.GetAsync(id);
        await _workshopManager.DeleteAsync(workshop);
    }

    private static IOrderedQueryable<Workshop> Sort(IQueryable<Workshop> query, string? sorting)
    {
        IOrderedQueryable<Workshop>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "name" => query.ApplyOrder(ordered, x => x.Name, descending),
                "location" => query.ApplyOrder(ordered, x => x.Location, descending),
                "creationtime" => query.ApplyOrder(ordered, x => x.CreationTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.OrderBy(x => x.Name);
    }
}
