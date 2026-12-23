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
/// 入库记录应用服务（M4-S3）。只读分页筛选：记录由入库动作随流水一并写入，应用层不提供增删改。
/// </summary>
[Authorize(MesPermissions.Inventories.Default)]
public class InboundRecordAppService : MesAppService, IInboundRecordAppService
{
    private readonly IRepository<InboundRecord, Guid> _inboundRecordRepository;
    private readonly IRepository<Material, Guid> _materialRepository;
    private readonly IRepository<Warehouse, Guid> _warehouseRepository;
    private readonly MesApplicationMappers _mappers;

    public InboundRecordAppService(
        IRepository<InboundRecord, Guid> inboundRecordRepository,
        IRepository<Material, Guid> materialRepository,
        IRepository<Warehouse, Guid> warehouseRepository,
        MesApplicationMappers mappers)
    {
        _inboundRecordRepository = inboundRecordRepository;
        _materialRepository = materialRepository;
        _warehouseRepository = warehouseRepository;
        _mappers = mappers;
    }

    /// <summary>
    /// 入库记录分页列表。支持按来源类型 / 物料 / 仓库 / 来源单据号 / 批次号过滤；
    /// 排序白名单见 <see cref="ApplySorting"/>，缺省按创建时间倒序。
    /// </summary>
    public virtual async Task<PagedResultDto<InboundRecordDto>> GetListAsync(GetInboundRecordsInput input)
    {
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);
        var query = await _inboundRecordRepository.GetQueryableAsync();

        if (input.SourceType.HasValue)
        {
            query = query.Where(record => record.SourceType == input.SourceType.Value);
        }

        if (input.MaterialId.HasValue)
        {
            query = query.Where(record => record.MaterialId == input.MaterialId.Value);
        }

        if (input.WarehouseId.HasValue)
        {
            query = query.Where(record => record.WarehouseId == input.WarehouseId.Value);
        }

        var sourceDocNo = MesQuerying.NormalizeFilter(input.SourceDocNo);
        if (sourceDocNo != null)
        {
            query = query.Where(record => record.SourceDocNo.ToLower().Contains(sourceDocNo));
        }

        var batchNo = MesQuerying.NormalizeFilter(input.BatchNo);
        if (batchNo != null)
        {
            query = query.Where(record => record.BatchNo != null && record.BatchNo.ToLower().Contains(batchNo));
        }

        var totalCount = await _inboundRecordRepository.AsyncExecuter.CountAsync(query);

        var items = new List<InboundRecordDto>();
        if (totalCount > 0)
        {
            query = ApplySorting(query, input.Sorting);
            var records = await _inboundRecordRepository.AsyncExecuter.ToListAsync(
                query.Skip(skipCount).Take(maxResultCount));

            var materials = await _materialRepository.LoadMaterialsAsync(
                records.Select(record => record.MaterialId));
            var warehouses = await _warehouseRepository.LoadWarehousesAsync(
                records.Select(record => record.WarehouseId));

            items = records
                .Select(record => _mappers.MapInboundRecord(record, materials, warehouses))
                .ToList();
        }

        return new PagedResultDto<InboundRecordDto>(totalCount, items);
    }

    /// <summary>
    /// 排序字段白名单：sourceType / sourceDocNo / materialId / warehouseId / qty / batchNo /
    /// creationTime，命中白名单外字段抛 <c>Mes:Querying:InvalidSorting</c>，缺省按创建时间倒序。
    /// </summary>
    private static IQueryable<InboundRecord> ApplySorting(IQueryable<InboundRecord> query, string? sorting)
    {
        IOrderedQueryable<InboundRecord>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "sourcetype" => query.ApplyOrder(ordered, record => record.SourceType, descending),
                "sourcedocno" => query.ApplyOrder(ordered, record => record.SourceDocNo, descending),
                "materialid" => query.ApplyOrder(ordered, record => record.MaterialId, descending),
                "warehouseid" => query.ApplyOrder(ordered, record => record.WarehouseId, descending),
                "qty" => query.ApplyOrder(ordered, record => record.Qty, descending),
                "batchno" => query.ApplyOrder(ordered, record => record.BatchNo, descending),
                "creationtime" => query.ApplyOrder(ordered, record => record.CreationTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.ApplyOrder(null, record => record.CreationTime, descending: true);
    }
}
