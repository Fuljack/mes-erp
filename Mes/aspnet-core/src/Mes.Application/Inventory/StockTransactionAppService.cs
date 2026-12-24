using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.Common;
using Mes.Materials;
using Mes.Permissions;
using Mes.Warehouses;
using Mes.WorkOrders;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Mes.Inventories;

/// <summary>
/// 库存流水应用服务（M4-S3）。
/// 流水不可改不可删：差错以红冲新流水表达；盘点调整是唯一的写入口，
/// 由领域层 <see cref="InventoryManager.AdjustAsync"/> 承接差额计算与凭证生成。
/// M4-S4：关闭 ABP 自动 API，端点由 <c>StockTransactionsController</c> 显式承载，
/// 避免 <c>/api/app/stock-transactions</c> 与 <c>/adjust</c> 出现重复路由。
/// </summary>
[RemoteService(IsEnabled = false)]
[Authorize(MesPermissions.Inventories.Default)]
public class StockTransactionAppService : MesAppService, IStockTransactionAppService
{
    private readonly IRepository<StockTransaction, Guid> _transactionRepository;
    private readonly IRepository<Material, Guid> _materialRepository;
    private readonly IRepository<Warehouse, Guid> _warehouseRepository;
    private readonly IRepository<WorkOrder, Guid> _workOrderRepository;
    private readonly InventoryManager _inventoryManager;
    private readonly MesApplicationMappers _mappers;

    public StockTransactionAppService(
        IRepository<StockTransaction, Guid> transactionRepository,
        IRepository<Material, Guid> materialRepository,
        IRepository<Warehouse, Guid> warehouseRepository,
        IRepository<WorkOrder, Guid> workOrderRepository,
        InventoryManager inventoryManager,
        MesApplicationMappers mappers)
    {
        _transactionRepository = transactionRepository;
        _materialRepository = materialRepository;
        _warehouseRepository = warehouseRepository;
        _workOrderRepository = workOrderRepository;
        _inventoryManager = inventoryManager;
        _mappers = mappers;
    }

    /// <summary>
    /// 流水分页列表。支持按类型 / 物料 / 仓库 / 关联单据号 / 发生时间区间过滤；
    /// 排序白名单见 <see cref="ApplySorting"/>，缺省按发生时间倒序（create_time DESC）。
    /// </summary>
    public virtual async Task<PagedResultDto<StockTransactionDto>> GetListAsync(GetStockTransactionsInput input)
    {
        var (skipCount, maxResultCount) = MesQuerying.NormalizePaging(input);
        var query = await _transactionRepository.GetQueryableAsync();

        if (input.Type.HasValue)
        {
            query = query.Where(transaction => transaction.TransactionType == input.Type.Value);
        }

        if (input.MaterialId.HasValue)
        {
            query = query.Where(transaction => transaction.MaterialId == input.MaterialId.Value);
        }

        if (input.WarehouseId.HasValue)
        {
            query = query.Where(transaction => transaction.WarehouseId == input.WarehouseId.Value);
        }

        var referenceDocNo = MesQuerying.NormalizeFilter(input.ReferenceDocNo);
        if (referenceDocNo != null)
        {
            query = query.Where(transaction =>
                transaction.ReferenceDocNo != null && transaction.ReferenceDocNo.ToLower().Contains(referenceDocNo));
        }

        if (input.CreateTimeFrom.HasValue)
        {
            query = query.Where(transaction => transaction.CreateTime >= input.CreateTimeFrom.Value);
        }

        if (input.CreateTimeTo.HasValue)
        {
            query = query.Where(transaction => transaction.CreateTime <= input.CreateTimeTo.Value);
        }

        var totalCount = await _transactionRepository.AsyncExecuter.CountAsync(query);

        var items = new List<StockTransactionDto>();
        if (totalCount > 0)
        {
            query = ApplySorting(query, input.Sorting);
            var transactions = await _transactionRepository.AsyncExecuter.ToListAsync(
                query.Skip(skipCount).Take(maxResultCount));

            var materials = await _materialRepository.LoadMaterialsAsync(
                transactions.Select(transaction => transaction.MaterialId));
            var warehouses = await _warehouseRepository.LoadWarehousesAsync(
                transactions.Select(transaction => transaction.WarehouseId));

            items = transactions
                .Select(transaction => _mappers.MapTransaction(transaction, materials, warehouses))
                .ToList();
        }

        return new PagedResultDto<StockTransactionDto>(totalCount, items);
    }

    /// <summary>
    /// 盘点调整（D-M4-8）：按「实盘 − 在库」差额生成盘盈入库或盘亏出库凭证；
    /// 差额为 0 时领域层不写流水、不取号，本层返回台账快照并附「无差异」提示。
    /// </summary>
    [Authorize(MesPermissions.Inventories.Adjust)]
    public virtual async Task<StockAdjustResultDto> AdjustAsync(StockAdjustInput input)
    {
        var result = await _inventoryManager.AdjustAsync(
            new AdjustInventoryInput(input.MaterialId, input.WarehouseId, input.CountedQty, input.Reason));

        return new StockAdjustResultDto
        {
            LedgerId = result.LedgerId,
            MaterialId = result.MaterialId,
            WarehouseId = result.WarehouseId,
            OnHandQty = result.OnHandQty,
            ReservedQty = result.ReservedQty,
            AvailableQty = result.AvailableQty,
            Delta = result.Delta,
            IsChanged = result.IsChanged,
            DocumentNo = result.DocumentNo,
            TransactionId = result.Transaction?.Id,
            Message = result.IsChanged ? null : L["Mes:Inventory:AdjustNoDifference"].Value
        };
    }

    /// <summary>
    /// 红冲（D-M4-4）：对已完成来源单据的流水生成反向 <c>Reversal</c> 流水，台账回到原流水发生前数值。
    /// <para>
    /// 单据状态由本层判定并下传：原流水关联单号能对上工单时，工单必须为 <see cref="WorkOrderStatus.Completed"/>；
    /// 对不上工单（盘点、外部单据）时不额外施加单据状态约束。领域层只认
    /// <see cref="ReverseInventoryInput.SourceDocumentCompleted"/> 布尔值，保持 D-M4-7 的单向依赖。
    /// </para>
    /// </summary>
    [Authorize(MesPermissions.Inventories.Adjust)]
    public virtual async Task<StockReverseResultDto> ReverseAsync(StockReverseInput input)
    {
        var original = await _transactionRepository.FindAsync(input.OriginalTransactionId);
        if (original == null)
        {
            throw new BusinessException(MesDomainErrorCodes.Inventory.OriginalTransactionMissing)
                .WithData("originalTransactionId", input.OriginalTransactionId);
        }

        var sourceDocumentCompleted = await IsSourceDocumentCompletedAsync(original);

        var result = await _inventoryManager.ReverseAsync(new ReverseInventoryInput(
            input.OriginalTransactionId,
            sourceDocumentCompleted,
            input.Reason));

        return new StockReverseResultDto
        {
            LedgerId = result.LedgerId,
            MaterialId = result.MaterialId,
            WarehouseId = result.WarehouseId,
            OnHandQty = result.OnHandQty,
            ReservedQty = result.ReservedQty,
            AvailableQty = result.AvailableQty,
            Delta = result.Delta,
            DocumentNo = result.DocumentNo,
            TransactionId = result.Transaction?.Id
        };
    }

    /// <summary>
    /// 判定原流水的来源单据是否已完成：按关联单号查工单，命中则要求 <c>Completed</c>；
    /// 关联单号为空或对不上工单（盘点 / 外部单据）时返回 true，不额外限制。
    /// </summary>
    private async Task<bool> IsSourceDocumentCompletedAsync(StockTransaction original)
    {
        var documentNo = original.ReferenceDocNo;
        if (string.IsNullOrWhiteSpace(documentNo))
        {
            return true;
        }

        var query = await _workOrderRepository.GetQueryableAsync();
        var order = await AsyncExecuter.FirstOrDefaultAsync(
            query.Where(order => order.OrderNo == documentNo));

        return order == null || order.Status == WorkOrderStatus.Completed;
    }

    /// <summary>
    /// 排序字段白名单：transactionType / materialId / warehouseId / qty / unitCost /
    /// referenceDocNo / createTime，命中白名单外字段抛 <c>Mes:Querying:InvalidSorting</c>，
    /// 缺省按发生时间倒序（create_time DESC）。
    /// </summary>
    private static IQueryable<StockTransaction> ApplySorting(IQueryable<StockTransaction> query, string? sorting)
    {
        IOrderedQueryable<StockTransaction>? ordered = null;

        foreach (var (field, descending) in MesQuerying.ParseSorting(sorting))
        {
            ordered = field.ToLowerInvariant() switch
            {
                "transactiontype" => query.ApplyOrder(ordered, transaction => transaction.TransactionType, descending),
                "materialid" => query.ApplyOrder(ordered, transaction => transaction.MaterialId, descending),
                "warehouseid" => query.ApplyOrder(ordered, transaction => transaction.WarehouseId, descending),
                "qty" => query.ApplyOrder(ordered, transaction => transaction.Qty, descending),
                "unitcost" => query.ApplyOrder(ordered, transaction => transaction.UnitCost, descending),
                "referencedocno" => query.ApplyOrder(ordered, transaction => transaction.ReferenceDocNo, descending),
                "createtime" => query.ApplyOrder(ordered, transaction => transaction.CreateTime, descending),
                _ => throw MesQuerying.InvalidSorting(field)
            };
        }

        return ordered ?? query.ApplyOrder(null, transaction => transaction.CreateTime, descending: true);
    }
}
