using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Materials;
using Mes.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace Mes.Boms;

/// <summary>
/// BOM 明细应用服务（M2-S3）。M2-S4 裁定 D-M2-1：明细不作为独立资源暴露，HTTP 入口统一为
/// <c>/api/app/bom-headers/{headerId}/lines</c>（见 <see cref="Mes.Controllers.BomLinesController"/>）。
/// 明细是聚合内子实体，所有写操作都经聚合根校验（<see cref="BomHeader.EnsureEditable"/>），
/// 跨聚合规则（子件存在性、环形引用预校验）交 <see cref="BomManager.AddLineAsync"/>。
/// </summary>
[RemoteService(IsEnabled = false)]
[Authorize(MesPermissions.Boms.Default)]
public class BomLineAppService : MesAppService, IBomLineAppService
{
    private readonly IRepository<BomHeader, Guid> _bomHeaderRepository;
    private readonly IRepository<Material, Guid> _materialRepository;
    private readonly BomManager _bomManager;
    private readonly MesApplicationMappers _mappers;

    /// <summary>构造函数注入。</summary>
    public BomLineAppService(
        IRepository<BomHeader, Guid> bomHeaderRepository,
        IRepository<Material, Guid> materialRepository,
        BomManager bomManager,
        MesApplicationMappers mappers)
    {
        _bomHeaderRepository = bomHeaderRepository;
        _materialRepository = materialRepository;
        _bomManager = bomManager;
        _mappers = mappers;
    }

    /// <inheritdoc />
    public async Task<List<BomLineDto>> GetListAsync(Guid headerId)
    {
        var header = await _bomHeaderRepository.GetAsync(headerId, includeDetails: true);
        var materials = await _materialRepository.LoadMaterialsAsync(header.Lines.Select(l => l.ChildMaterialId));

        return header.Lines
            .OrderBy(l => l.BomLevel)
            .ThenBy(l => l.CreationTime)
            .Select(l => _mappers.MapLine(l, materials))
            .ToList();
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Boms.Manage)]
    [ProducesResponseType(typeof(BomLineDto), StatusCodes.Status201Created)]
    public async Task<BomLineDto> CreateAsync(Guid headerId, CreateBomLineDto input)
    {
        var header = await _bomHeaderRepository.GetAsync(headerId, includeDetails: true);
        var line = await _bomManager.AddLineAsync(
            header,
            input.ChildMaterialId,
            input.Quantity,
            input.LossRate,
            input.BomLevel);

        await _bomHeaderRepository.UpdateAsync(header);

        var materials = await _materialRepository.LoadMaterialsAsync(new[] { input.ChildMaterialId });
        return _mappers.MapLine(line, materials);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Boms.Manage)]
    [ProducesResponseType(typeof(List<BomLineDto>), StatusCodes.Status201Created)]
    public async Task<List<BomLineDto>> CreateBatchAsync(Guid headerId, CreateBomLinesDto input)
    {
        var header = await _bomHeaderRepository.GetAsync(headerId, includeDetails: true);
        header.EnsureEditable();

        var lines = new List<BomLine>(input.Items.Count);
        foreach (var item in input.Items)
        {
            // 逐条走领域服务：任一明细不合法整批失败，事务随 UoW 回滚
            lines.Add(await _bomManager.AddLineAsync(
                header,
                item.ChildMaterialId,
                item.Quantity,
                item.LossRate,
                item.BomLevel));
        }

        await _bomHeaderRepository.UpdateAsync(header);

        var materials = await _materialRepository.LoadMaterialsAsync(lines.Select(l => l.ChildMaterialId));
        return lines.Select(l => _mappers.MapLine(l, materials)).ToList();
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Boms.Manage)]
    public async Task<BomLineDto> UpdateAsync(Guid headerId, Guid lineId, UpdateBomLineDto input)
    {
        var header = await _bomHeaderRepository.GetAsync(headerId, includeDetails: true);
        header.EnsureEditable();

        var line = header.FindLine(lineId)
                   ?? throw new BusinessException(MesDomainErrorCodes.Bom.LineNotFound);

        header.ChangeLineQuantity(lineId, input.Quantity);
        header.ChangeLineLossRate(lineId, input.LossRate);
        header.ChangeLineBomLevel(lineId, input.BomLevel);

        await _bomHeaderRepository.UpdateAsync(header);

        var materials = await _materialRepository.LoadMaterialsAsync(new[] { line.ChildMaterialId });
        return _mappers.MapLine(line, materials);
    }

    /// <inheritdoc />
    [Authorize(MesPermissions.Boms.Manage)]
    public async Task DeleteAsync(Guid headerId, Guid lineId)
    {
        var header = await _bomHeaderRepository.GetAsync(headerId, includeDetails: true);
        header.EnsureEditable();

        header.RemoveLine(lineId);
        await _bomHeaderRepository.UpdateAsync(header);
    }
}
