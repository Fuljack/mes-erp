using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Common;
using Mes.Materials;
using Mes.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Mes.Boms;

/// <summary>
/// BOM 头应用服务（M2-S3，API规范.md §8.2：/api/app/bom-headers）。
/// 应用层只做编排：跨聚合规则与状态机交给 <see cref="BomManager"/>，展开算法交给 <see cref="BomExpansionService"/>，
/// 聚合内部校验由 <see cref="BomHeader"/> 自身负责。
/// </summary>
[Authorize(MesPermissions.Boms.Default)]
public class BomHeaderAppService : MesAppService, IBomHeaderAppService
{
    private readonly IRepository<BomHeader, Guid> _bomHeaderRepository;
    private readonly IRepository<Material, Guid> _materialRepository;
    private readonly BomManager _bomManager;
    private readonly BomExpansionService _bomExpansionService;
    private readonly MesApplicationMappers _mappers;

    /// <summary>构造函数注入。</summary>
    public BomHeaderAppService(
        IRepository<BomHeader, Guid> bomHeaderRepository,
        IRepository<Material, Guid> materialRepository,
        BomManager bomManager,
        BomExpansionService bomExpansionService,
        MesApplicationMappers mappers)
    {
        _bomHeaderRepository = bomHeaderRepository;
        _materialRepository = materialRepository;
        _bomManager = bomManager;
        _bomExpansionService = bomExpansionService;
        _mappers = mappers;
    }

    /// <inheritdoc />
    public async Task<PagedResultDto<BomHeaderDto>> GetListAsync(GetBomHeadersInput input)
    {
        var query = await _bomHeaderRepository.GetQueryableAsync();

        var filter = MesQuerying.NormalizeFilter(input.Filter);
        if (filter != null)
        {
            // 关键字同时匹配版本号与父件物料编码/名称：先查出命中的物料 ID，再并入主查询（避免 JOIN 失配）
            var materialQuery = await _materialRepository.GetQueryableAsync();
            var matchedMaterialIds = await AsyncExecuter.ToListAsync(
                materialQuery
                    .Where(m => m.Code.ToLower().Contains(filter) || m.Name.ToLower().Contains(filter))
                    .Select(m => m.Id));

            query = query.Where(h =>
                h.VersionNo.ToLower().Contains(filter) || matchedMaterialIds.Contains(h.ProductMaterialId));
        }

        if (input.ProductMaterialId.HasValue)
        {
            query = query.Where(h => h.ProductMaterialId == input.ProductMaterialId.Value);
        }

        if (input.Status.HasValue)
        {
            query = query.Where(h => h.Status == input.Status.Value);
        }

        var totalCount = await AsyncExecuter.CountAsync(query);
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);

        // 列表页需要展示明细行数：用聚合内集合的 COUNT 子查询一次带出，避免逐行查询
        var rows = await AsyncExecuter.ToListAsync(
            Sort(query, input.Sorting)
                .Skip(skipCount)
                .Take(maxResultCount)
                .Select(h => new { Header = h, LineCount = h.Lines.Count }));

        var materials = await _materialRepository.LoadMaterialsAsync(rows.Select(r => r.Header.ProductMaterialId));

        var items = new List<BomHeaderDto>(rows.Count);
        foreach (var row in rows)
        {
            var dto = MapHeader(row.Header, materials, includeLines: false);
            dto.LineCount = row.LineCount;
            items.Add(dto);
        }

        return new PagedResultDto<BomHeaderDto>(totalCount, items);
    }

    /// <inheritdoc />
    public async Task<BomHeaderDto> GetAsync(Guid id)
    {
        var header = await _bomHeaderRepository.GetAsync(id, includeDetails: true);
        return await MapHeaderAsync(header, includeLines: true);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Boms.Manage)]
    [ProducesResponseType(typeof(BomHeaderDto), StatusCodes.Status201Created)]
    public async Task<BomHeaderDto> CreateAsync(CreateUpdateBomHeaderDto input)
    {
        var header = await _bomManager.CreateAsync(input.ProductMaterialId, input.VersionNo, input.EffectiveDate);
        return await MapHeaderAsync(header, includeLines: true);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Boms.Manage)]
    public async Task<BomHeaderDto> UpdateAsync(Guid id, CreateUpdateBomHeaderDto input)
    {
        var header = await _bomHeaderRepository.GetAsync(id, includeDetails: true);
        header.EnsureEditable();

        if (header.ProductMaterialId != input.ProductMaterialId)
        {
            // 变更父件：父件须存在，且（新父件 + 版本号）在租户内唯一
            await _bomManager.EnsureProductMaterialExistsAsync(input.ProductMaterialId);
            await _bomManager.CheckVersionDuplicatedAsync(input.ProductMaterialId, input.VersionNo, header.Id);
            header.SetProductMaterial(input.ProductMaterialId);
            header.ChangeVersionNo(input.VersionNo);
        }
        else
        {
            await _bomManager.ChangeVersionAsync(header, input.VersionNo);
        }

        header.SetEffectiveDate(input.EffectiveDate);
        await _bomHeaderRepository.UpdateAsync(header);

        return await MapHeaderAsync(header, includeLines: true);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Boms.Manage)]
    public async Task DeleteAsync(Guid id)
    {
        var header = await _bomHeaderRepository.GetAsync(id, includeDetails: true);
        // 仅草稿可删；已提交/已生效的版本请走作废（cancel），保留审计链路
        header.EnsureEditable();
        await _bomHeaderRepository.DeleteAsync(header);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Boms.Manage)]
    public async Task<BomHeaderDto> SubmitAsync(Guid id)
    {
        var header = await _bomHeaderRepository.GetAsync(id, includeDetails: true);
        await _bomManager.SubmitAsync(header);
        await _bomHeaderRepository.UpdateAsync(header);
        return await MapHeaderAsync(header, includeLines: true);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Boms.Manage)]
    public async Task<BomHeaderDto> ApproveAsync(Guid id)
    {
        var header = await _bomHeaderRepository.GetAsync(id, includeDetails: true);
        await _bomManager.ApproveAsync(header);
        await _bomHeaderRepository.UpdateAsync(header);
        return await MapHeaderAsync(header, includeLines: true);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Boms.Manage)]
    public async Task<BomHeaderDto> RejectAsync(Guid id)
    {
        var header = await _bomHeaderRepository.GetAsync(id, includeDetails: true);
        await _bomManager.RejectAsync(header);
        await _bomHeaderRepository.UpdateAsync(header);
        return await MapHeaderAsync(header, includeLines: true);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Boms.Manage)]
    public async Task<BomHeaderDto> CancelAsync(Guid id)
    {
        var header = await _bomHeaderRepository.GetAsync(id, includeDetails: true);
        await _bomManager.CancelAsync(header);
        await _bomHeaderRepository.UpdateAsync(header);
        return await MapHeaderAsync(header, includeLines: true);
    }

    /// <inheritdoc />
    public async Task<BomExpansionDto> ExpandAsync(Guid id, ExpandBomHeaderInput input)
    {
        input ??= new ExpandBomHeaderInput();

        // 按头 id 展开不校验生效状态（D-M2-6）：Draft 也允许试算
        var header = await _bomHeaderRepository.GetAsync(id, includeDetails: true);
        var result = await _bomExpansionService.ExpandAsync(header, input.MaxLevel, input.IncludeLossRate);

        var materials = await _materialRepository.LoadMaterialsAsync(
            result.Items.Select(i => i.MaterialId).Append(result.RootMaterialId));

        var dto = new BomExpansionDto
        {
            RootHeaderId = result.RootHeaderId,
            RootMaterialId = result.RootMaterialId,
            MaxLevel = result.MaxLevel,
            MaxLevelReached = result.MaxLevelReached,
            ReachedLevel = result.ReachedLevel,
            HeaderCacheHits = result.HeaderCacheHits,
            HeaderCacheMisses = result.HeaderCacheMisses
        };

        if (materials.TryGetValue(result.RootMaterialId, out var rootMaterial))
        {
            dto.RootMaterialCode = rootMaterial.Code;
            dto.RootMaterialName = rootMaterial.Name;
        }

        foreach (var item in result.Items)
        {
            var itemDto = new BomExpansionItemDto
            {
                MaterialId = item.MaterialId,
                Level = item.Level,
                TotalUsage = item.TotalUsage
            };

            if (materials.TryGetValue(item.MaterialId, out var material))
            {
                itemDto.MaterialCode = material.Code;
                itemDto.MaterialName = material.Name;
                itemDto.Unit = material.Unit;
            }

            dto.Items.Add(itemDto);
        }

        return dto;
    }

    private async Task<BomHeaderDto> MapHeaderAsync(BomHeader header, bool includeLines)
    {
        var ids = new List<Guid> { header.ProductMaterialId };
        if (includeLines)
        {
            ids.AddRange(header.Lines.Select(l => l.ChildMaterialId));
        }

        var materials = await _materialRepository.LoadMaterialsAsync(ids);
        return MapHeader(header, materials, includeLines);
    }

    private BomHeaderDto MapHeader(
        BomHeader header,
        IReadOnlyDictionary<Guid, Material> materials,
        bool includeLines)
    {
        var dto = _mappers.MapToBomHeaderDto(header);

        if (materials.TryGetValue(header.ProductMaterialId, out var product))
        {
            dto.ProductMaterialCode = product.Code;
            dto.ProductMaterialName = product.Name;
        }

        if (includeLines)
        {
            dto.Lines = header.Lines
                .OrderBy(l => l.BomLevel)
                .ThenBy(l => l.CreationTime)
                .Select(l => _mappers.MapLine(l, materials))
                .ToList();
            dto.LineCount = dto.Lines.Count;
        }

        return dto;
    }

    private static IOrderedQueryable<BomHeader> Sort(IQueryable<BomHeader> query, string? sorting)
    {
        IOrderedQueryable<BomHeader>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "versionno" => query.ApplyOrder(ordered, x => x.VersionNo, descending),
                "status" => query.ApplyOrder(ordered, x => x.Status, descending),
                "effectivedate" => query.ApplyOrder(ordered, x => x.EffectiveDate, descending),
                "productmaterialid" => query.ApplyOrder(ordered, x => x.ProductMaterialId, descending),
                "creationtime" => query.ApplyOrder(ordered, x => x.CreationTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.OrderByDescending(x => x.CreationTime);
    }
}
