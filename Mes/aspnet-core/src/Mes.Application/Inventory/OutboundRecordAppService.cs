using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.Common;
using Mes.Materials;
using Mes.Permissions;
using Mes.Warehouses;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Mes.Inventories;

/// <summary>
/// 出库记录应用服务（M4-S3）。只读分页筛选：记录由出库动作随流水一并写入，应用层不提供增删改。
/// </summary>
[Authorize(MesPermissions.Inventories.Default)]
public class OutboundRecordAppService : MesAppService, IOutboundRecordAppService
{
    private readonly IRepository<OutboundRecord, Guid> _outboundRecordRepository;
    private readonly IRepository<Material, Guid> _materialRepository;
    private readonly IRepository<Warehouse, Guid> _warehouseRepository;
    private readonly MesApplicationMappers _mappers;

    public OutboundRecordAppService(
        IRepository<OutboundRecord, Guid> outboundRecordRepository,
        IRepository<Material, Guid> materialRepository,
        IRepository<Warehouse, Guid> warehouseRepository,
        MesApplicationMappers mappers)
    {
        _outboundRecordRepository = outboundRecordRepository;
        _materialRepository = materialRepository;
        _warehouseRepository = warehouseRepository;
        _mappers = mappers;
    }

    /// <summary>
    /// 出库记录分页列表。支持按去向类型 / 物料 / 仓库 / 去向单据号过滤；
    /// 排序白名单见 <see cref="ApplySorting"/>，缺省按创建时间倒序。
    /// </summary>
    public virtual async Task<PagedResultDto<OutboundRecordDto>> GetListAsync(GetOutboundRecordsInput input)
    {
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);
        var query = await _outboundRecordRepository.GetQueryableAsync();

        if (input.TargetType.HasValue)
        {
            query = query.Where(record => record.TargetType == input.TargetType.Value);
        }

        if (input.MaterialId.HasValue)
        {
            query = query.Where(record => record.MaterialId == input.MaterialId.Value);
        }

        if (input.WarehouseId.HasValue)
        {
            query = query.Where(record => record.WarehouseId == input.WarehouseId.Value);
        }

        var targetDocNo = MesQuerying.NormalizeFilter(input.TargetDocNo);
        if (targetDocNo != null)
        {
            query = query.Where(record => record.TargetDocNo.ToLower().Contains(targetDocNo));
        }

        var totalCount = await _outboundRecordRepository.AsyncExecuter.CountAsync(query);

        var items = new List<OutboundRecordDto>();
        if (totalCount > 0)
        {
            query = ApplySorting(query, input.Sorting);
            var records = await _outboundRecordRepository.AsyncExecuter.ToListAsync(
                query.Skip(skipCount).Take(maxResultCount));

            var materials = await _materialRepository.LoadMaterialsAsync(
                records.Select(record => record.MaterialId));
            var warehouses = await _warehouseRepository.LoadWarehousesAsync(
                records.Select(record => record.WarehouseId));

            items = records
                .Select(record => _mappers.MapOutboundRecord(record, materials, warehouses))
                .ToList();
        }

        return new PagedResultDto<OutboundRecordDto>(totalCount, items);
    }

    /// <summary>
    /// 排序字段白名单：targetType / targetDocNo / materialId / warehouseId / qty / creationTime，
    /// 命中白名单外字段抛 <c>Mes:Querying:InvalidSorting</c>，缺省按创建时间倒序。
    /// </summary>
    private static IQueryable<OutboundRecord> ApplySorting(IQueryable<OutboundRecord> query, string? sorting)
    {
        IOrderedQueryable<OutboundRecord>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "targettype" => query.ApplyOrder(ordered, record => record.TargetType, descending),
                "targetdocno" => query.ApplyOrder(ordered, record => record.TargetDocNo, descending),
                "materialid" => query.ApplyOrder(ordered, record => record.MaterialId, descending),
                "warehouseid" => query.ApplyOrder(ordered, record => record.WarehouseId, descending),
                "qty" => query.ApplyOrder(ordered, record => record.Qty, descending),
                "creationtime" => query.ApplyOrder(ordered, record => record.CreationTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.ApplyOrder(null, record => record.CreationTime, descending: true);
    }
}
