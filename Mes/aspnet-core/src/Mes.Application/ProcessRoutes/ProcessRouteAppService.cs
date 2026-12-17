using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;
using Mes.Common;
using Mes.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace Mes.ProcessRoutes;

/// <summary>
/// 工艺路线应用服务（API规范.md §8.1 工艺路线接口）。
/// 产品物料必填与存在性、名称唯一性由 <see cref="ProcessRouteManager"/> 承担；工序相关规则由聚合内部保证。
/// </summary>
[Authorize(MesPermissions.ProcessRoutes.Default)]
public class ProcessRouteAppService : MesAppService, IProcessRouteAppService
{
    private readonly IRepository<ProcessRoute, Guid> _processRouteRepository;
    private readonly ProcessRouteManager _processRouteManager;
    private readonly MesApplicationMappers _mappers;

    public ProcessRouteAppService(
        IRepository<ProcessRoute, Guid> processRouteRepository,
        ProcessRouteManager processRouteManager,
        MesApplicationMappers mappers)
    {
        _processRouteRepository = processRouteRepository;
        _processRouteManager = processRouteManager;
        _mappers = mappers;
    }

    /// <inheritdoc />
    public async Task<PagedResultDto<ProcessRouteDto>> GetListAsync(GetProcessRoutesInput input)
    {
        var query = await _processRouteRepository.GetQueryableAsync();

        var filter = MesQuerying.NormalizeFilter(input.Filter);
        if (filter != null)
        {
            query = query.Where(x => x.Name.ToLower().Contains(filter));
        }

        if (input.ProductMaterialId.HasValue)
        {
            query = query.Where(x => x.ProductMaterialId == input.ProductMaterialId.Value);
        }

        var totalCount = await AsyncExecuter.CountAsync(query);
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);

        var items = await AsyncExecuter.ToListAsync(
            Sort(query, input.Sorting).Skip(skipCount).Take(maxResultCount));

        return new PagedResultDto<ProcessRouteDto>(
            totalCount,
            items.Select(_mappers.MapToProcessRouteDto).ToList());
    }

    /// <inheritdoc />
    public async Task<ProcessRouteDto> GetAsync(Guid id)
    {
        var route = await _processRouteRepository.GetAsync(id);
        return _mappers.MapToProcessRouteDto(route);
    }

    /// <inheritdoc />
    [ProducesResponseType(typeof(ProcessRouteDto), StatusCodes.Status201Created)]
    [Authorize(MesPermissions.ProcessRoutes.Manage)]
    public async Task<ProcessRouteDto> CreateAsync(CreateUpdateProcessRouteDto input)
    {
        var route = await _processRouteManager.CreateAsync(input.ProductMaterialId, input.Name, input.Description);
        return _mappers.MapToProcessRouteDto(route);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.ProcessRoutes.Manage)]
    public async Task<ProcessRouteDto> UpdateAsync(Guid id, CreateUpdateProcessRouteDto input)
    {
        var route = await _processRouteRepository.GetAsync(id);

        if (route.ProductMaterialId != input.ProductMaterialId)
        {
            await _processRouteManager.ChangeProductMaterialAsync(route, input.ProductMaterialId);
        }

        if (!string.Equals(route.Name, input.Name, StringComparison.Ordinal))
        {
            await _processRouteManager.RenameAsync(route, input.Name);
        }

        if (!string.Equals(route.Description, input.Description, StringComparison.Ordinal))
        {
            route.SetDescription(input.Description);
        }

        await _processRouteRepository.UpdateAsync(route);

        return _mappers.MapToProcessRouteDto(route);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.ProcessRoutes.Manage)]
    public async Task DeleteAsync(Guid id)
    {
        var route = await _processRouteRepository.GetAsync(id, includeDetails: true);

        // D11：删除链路的引用校验钩子（当前无真实引用可校验，原因为工单表未落地，见 ProcessRouteManager 注释）。
        await _processRouteManager.EnsureCanBeDeletedAsync(route);

        await _processRouteRepository.DeleteAsync(route);
    }

    /// <inheritdoc />
    /// <remarks>
    /// D13/D3：工序入口只保留显式控制器 ProcessRouteStepsController 映射的
    /// /api/app/process-routes/{id}/steps，本方法禁用 ABP 约定式端点生成，避免同一路由多重匹配。
    /// </remarks>
    [RemoteService(IsEnabled = false)]
    public async Task<ListResultDto<ProcessStepDto>> GetStepsAsync(Guid id)
    {
        // 工序是聚合内子实体，必须显式 WithDetails 加载，否则集合恒为空
        var route = await GetRouteWithStepsAsync(id);

        var steps = route.GetOrderedSteps();

        return new ListResultDto<ProcessStepDto>(
            steps.Select(_mappers.MapToProcessStepDto).ToList());
    }

    /// <inheritdoc />
    /// <remarks>
    /// D13/D3：工序入口只保留显式控制器 ProcessRouteStepsController 映射的
    /// /api/app/process-routes/{id}/steps，本方法禁用 ABP 约定式端点生成。
    /// </remarks>
    [Authorize(MesPermissions.ProcessRoutes.Manage)]
    [RemoteService(IsEnabled = false)]
    public async Task<ProcessStepDto> CreateStepAsync(Guid id, CreateUpdateProcessStepDto input)
    {
        var route = await GetRouteWithStepsAsync(id);

        // D15：客户端传入的 sequenceNo 优先；未传时由 GetNextSequenceNo 取当前最大序号 +1；
        // 与既有工序序号冲突时由聚合 EnsureSequenceNoUnique 抛 Mes:ProcessStep:SequenceDuplicated。
        var step = _processRouteManager.AddStep(route, input.StepName, input.StandardHours, input.SequenceNo);

        await _processRouteRepository.UpdateAsync(route);

        return _mappers.MapToProcessStepDto(step);
    }

    /// <summary>
    /// 加载工艺路线聚合并一并加载聚合内工序集合。
    /// 默认仓储不会自动加载子集合，缺少此加载会导致工序列表恒为空、序号唯一校验失效。
    /// </summary>
    private async Task<ProcessRoute> GetRouteWithStepsAsync(Guid id)
    {
        var query = await _processRouteRepository.WithDetailsAsync(x => x.Steps);

        return await AsyncExecuter.FirstOrDefaultAsync(query, x => x.Id == id)
               ?? throw new EntityNotFoundException(typeof(ProcessRoute), id);
    }

    private static IOrderedQueryable<ProcessRoute> Sort(IQueryable<ProcessRoute> query, string? sorting)
    {
        IOrderedQueryable<ProcessRoute>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "name" => query.ApplyOrder(ordered, x => x.Name, descending),
                "productmaterialid" => query.ApplyOrder(ordered, x => x.ProductMaterialId, descending),
                "creationtime" => query.ApplyOrder(ordered, x => x.CreationTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.OrderBy(x => x.Name);
    }
}
