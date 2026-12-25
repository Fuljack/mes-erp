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
using Volo.Abp.Domain.Repositories;

namespace Mes.Materials;

/// <summary>
/// 物料应用服务（API规范.md §8.1 物料接口）。
/// 唯一性、引用约束、默认仓库存在性等规则统一由 <see cref="MaterialManager"/> 承担，应用层不重复实现。
/// </summary>
[Authorize(MesPermissions.Materials.Default)]
public class MaterialAppService : MesAppService, IMaterialAppService
{
    private readonly IRepository<Material, Guid> _materialRepository;
    private readonly MaterialManager _materialManager;
    private readonly MesApplicationMappers _mappers;

    public MaterialAppService(
        IRepository<Material, Guid> materialRepository,
        MaterialManager materialManager,
        MesApplicationMappers mappers)
    {
        _materialRepository = materialRepository;
        _materialManager = materialManager;
        _mappers = mappers;
    }

    /// <inheritdoc />
    public async Task<PagedResultDto<MaterialDto>> GetListAsync(GetMaterialsInput input)
    {
        var query = await _materialRepository.GetQueryableAsync();

        var filter = MesQuerying.NormalizeFilter(input.Filter);
        if (filter != null)
        {
            query = query.Where(x => x.Code.ToLower().Contains(filter) || x.Name.ToLower().Contains(filter));
        }

        if (input.Category.HasValue)
        {
            query = query.Where(x => x.Category == input.Category.Value);
        }

        if (input.IsActive.HasValue)
        {
            query = query.Where(x => x.IsActive == input.IsActive.Value);
        }

        var totalCount = await AsyncExecuter.CountAsync(query);
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);

        var items = await AsyncExecuter.ToListAsync(
            Sort(query, input.Sorting).Skip(skipCount).Take(maxResultCount));

        return new PagedResultDto<MaterialDto>(
            totalCount,
            items.Select(_mappers.MapToMaterialDto).ToList());
    }

    /// <inheritdoc />
    public async Task<MaterialDto> GetAsync(Guid id)
    {
        var material = await _materialRepository.GetAsync(id);
        return _mappers.MapToMaterialDto(material);
    }

    /// <inheritdoc />
    [ProducesResponseType(typeof(MaterialDto), StatusCodes.Status201Created)]
    [Authorize(MesPermissions.Materials.Create)]
    public async Task<MaterialDto> CreateAsync(CreateUpdateMaterialDto input)
    {
        var material = await _materialManager.CreateAsync(
            input.Code,
            input.Name,
            input.Unit,
            input.Category,
            input.Spec,
            input.DefaultWarehouseId,
            input.SafetyStockQty);

        if (!input.IsActive)
        {
            material.Deactivate();
            await _materialRepository.UpdateAsync(material);
        }

        return _mappers.MapToMaterialDto(material);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Materials.Update)]
    public async Task<MaterialDto> UpdateAsync(Guid id, CreateUpdateMaterialDto input)
    {
        var material = await _materialRepository.GetAsync(id);

        // 乐观锁：请求携带的并发戳与当前库中不一致，说明该数据已被他人修改，拒绝覆盖。
        if (!string.IsNullOrWhiteSpace(input.ConcurrencyStamp)
            && !string.Equals(material.ConcurrencyStamp, input.ConcurrencyStamp, StringComparison.Ordinal))
        {
            throw new BusinessException(MesDomainErrorCodes.Material.ConcurrencyConflict);
        }

        material.ConcurrencyStamp = Guid.NewGuid().ToString("N");

        if (!string.Equals(material.Code, input.Code, StringComparison.Ordinal))
        {
            await _materialManager.ChangeCodeAsync(material, input.Code);
        }

        await _materialManager.ChangeBasicInfoAsync(material, input.Name, input.Spec, input.Unit, input.Category);

        if (material.SafetyStockQty != input.SafetyStockQty)
        {
            material.ChangeSafetyStock(input.SafetyStockQty);
        }

        if (material.DefaultWarehouseId != input.DefaultWarehouseId)
        {
            await _materialManager.SetDefaultWarehouseAsync(material, input.DefaultWarehouseId);
        }

        if (input.IsActive)
        {
            material.Activate();
        }
        else
        {
            material.Deactivate();
        }

        await _materialRepository.UpdateAsync(material);

        return _mappers.MapToMaterialDto(material);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Materials.Delete)]
    public async Task DeleteAsync(Guid id)
    {
        var material = await _materialRepository.GetAsync(id);
        await _materialManager.DeleteAsync(material);
    }

    private static IOrderedQueryable<Material> Sort(IQueryable<Material> query, string? sorting)
    {
        IOrderedQueryable<Material>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "code" => query.ApplyOrder(ordered, x => x.Code, descending),
                "name" => query.ApplyOrder(ordered, x => x.Name, descending),
                "spec" => query.ApplyOrder(ordered, x => x.Spec, descending),
                "unit" => query.ApplyOrder(ordered, x => x.Unit, descending),
                "category" => query.ApplyOrder(ordered, x => x.Category, descending),
                "safetystockqty" => query.ApplyOrder(ordered, x => x.SafetyStockQty, descending),
                "isactive" => query.ApplyOrder(ordered, x => x.IsActive, descending),
                "creationtime" => query.ApplyOrder(ordered, x => x.CreationTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.OrderByDescending(x => x.CreationTime);
    }
}
