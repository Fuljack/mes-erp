using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mes.Boms;
using Mes.Documents;
using Mes.ProcessRoutes;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;

namespace Mes.WorkOrders;

/// <summary>
/// 工单领域服务（M3-S2）。承载创建（锁定生效 BOM 版本 + 展开领料明细）、
/// 下单/完工前置校验（D-M3-3、需求文档 §7.3）与状态流转编排（委托 <see cref="WorkOrderStateMachine"/>）。
/// BOM 展开算法直接复用 M2 的 <see cref="BomExpansionService"/>，不在此重写用量口径。
/// </summary>
public class WorkOrderManager : DomainService
{
    /// <summary>完工产出阈值：实际产量 ≥ 计划产量 × 95%（需求文档 §7.3 ②，T-WO-05 用 94% 反证）。</summary>
    public const decimal CompletionOutputThreshold = 0.95m;

    private readonly IRepository<WorkOrder, Guid> _workOrderRepository;
    private readonly IRepository<BomHeader, Guid> _bomHeaderRepository;
    private readonly IRepository<ProcessRoute, Guid> _processRouteRepository;
    private readonly BomManager _bomManager;
    private readonly BomExpansionService _bomExpansionService;
    private readonly DocumentNumberGenerator _documentNumberGenerator;
    private readonly IGuidGenerator _guidGenerator;

    public WorkOrderManager(
        IRepository<WorkOrder, Guid> workOrderRepository,
        IRepository<BomHeader, Guid> bomHeaderRepository,
        IRepository<ProcessRoute, Guid> processRouteRepository,
        BomManager bomManager,
        BomExpansionService bomExpansionService,
        DocumentNumberGenerator documentNumberGenerator,
        IGuidGenerator guidGenerator)
    {
        _workOrderRepository = workOrderRepository;
        _bomHeaderRepository = bomHeaderRepository;
        _processRouteRepository = processRouteRepository;
        _bomManager = bomManager;
        _bomExpansionService = bomExpansionService;
        _documentNumberGenerator = documentNumberGenerator;
        _guidGenerator = guidGenerator;
    }

    /// <summary>
    /// 创建工单（A3~A6）：取号（未传 orderNo 时）→ 查重 → 锁定生效 BOM 版本 →
    /// 展开 BOM 写领料明细（应领量 = 展开用量 × 计划产量）→ 落库。
    /// 无生效 BOM 版本抛 <see cref="MesDomainErrorCodes.Bom.NoActiveVersion"/>；
    /// 计划量/日期非法由聚合根抛 <see cref="MesDomainErrorCodes.WorkOrder.InvalidPlannedQty"/> /
    /// <see cref="MesDomainErrorCodes.WorkOrder.InvalidPlannedDateRange"/>。
    /// </summary>
    public virtual async Task<WorkOrder> CreateAsync(
        Guid productMaterialId,
        decimal plannedQty,
        DateTime plannedStartDate,
        DateTime plannedEndDate,
        Guid? routeId = null,
        string? orderNo = null,
        Guid? id = null,
        CancellationToken cancellationToken = default)
    {
        var finalOrderNo = string.IsNullOrWhiteSpace(orderNo)
            ? await _documentNumberGenerator.GenerateWorkOrderNoAsync(cancellationToken: cancellationToken)
            : orderNo!.Trim();

        await CheckOrderNoDuplicatedAsync(finalOrderNo, cancellationToken: cancellationToken);

        var bomHeader = await _bomManager.GetActiveVersionAsync(productMaterialId);

        if (routeId.HasValue)
        {
            var route = await _processRouteRepository.FindAsync(routeId.Value, includeDetails: false, cancellationToken: cancellationToken);
            if (route == null)
            {
                throw new BusinessException(MesDomainErrorCodes.ProcessRoute.NotFound)
                    .WithData("routeId", routeId.Value);
            }
        }

        var workOrder = new WorkOrder(
            id ?? _guidGenerator.Create(),
            finalOrderNo,
            productMaterialId,
            bomHeader.Id,
            plannedQty,
            plannedStartDate,
            plannedEndDate);

        workOrder.SetRoute(routeId);

        // 创建即展开（D-M3-3）：用量口径沿用 M2（用量 × (1+损耗率)）再乘计划产量。
        var expansion = await _bomExpansionService.ExpandAsync(bomHeader);

        foreach (var item in expansion.Items)
        {
            if (item.SourceBomLineId == Guid.Empty)
            {
                throw new BusinessException(MesDomainErrorCodes.Bom.LineNotFound)
                    .WithData("materialId", item.MaterialId);
            }

            var requiredQty = Math.Round(item.TotalUsage * plannedQty, 4, MidpointRounding.AwayFromZero);
            if (requiredQty <= 0m)
            {
                continue;
            }

            workOrder.AddMaterial(
                _guidGenerator.Create(),
                item.SourceBomLineId,
                item.MaterialId,
                requiredQty);
        }

        return await _workOrderRepository.InsertAsync(workOrder, autoSave: true, cancellationToken: cancellationToken);
    }

    /// <summary>工单号租户内唯一校验（uk_work_orders_tenant_order_no 的应用层前置提示）。</summary>
    public virtual async Task CheckOrderNoDuplicatedAsync(
        string orderNo,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(orderNo))
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.OrderNoRequired);
        }

        var exists = await _workOrderRepository.AnyAsync(
            w => w.OrderNo == orderNo && (excludeId == null || w.Id != excludeId.Value),
            cancellationToken);

        if (exists)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.OrderNoDuplicated)
                .WithData("orderNo", orderNo);
        }
    }

    /// <summary>
    /// 下达前置校验（D-M3-3）：创建时锁定的 BOM 版本必须仍为 Approved，
    /// 否则抛 <see cref="MesDomainErrorCodes.WorkOrder.BomVersionObsolete"/>。
    /// </summary>
    public virtual async Task EnsureCanReleaseAsync(WorkOrder order, CancellationToken cancellationToken = default)
    {
        Check.NotNull(order, nameof(order));

        WorkOrderStateMachine.EnsureCanTransit(order, WorkOrderStatus.Released);

        var bomHeader = await _bomHeaderRepository.FindAsync(order.BomHeaderId, includeDetails: false, cancellationToken: cancellationToken);
        if (bomHeader == null || bomHeader.Status != DocumentStatus.Approved)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.BomVersionObsolete)
                .WithData("workOrderId", order.Id)
                .WithData("bomHeaderId", order.BomHeaderId)
                .WithData("status", bomHeader == null ? "NotFound" : bomHeader.Status.ToString());
        }
    }

    /// <summary>下达：Created → Released。</summary>
    public virtual async Task<WorkOrder> ReleaseAsync(WorkOrder order, CancellationToken cancellationToken = default)
    {
        await EnsureCanReleaseAsync(order, cancellationToken);
        order.SetStatus(WorkOrderStatus.Released);
        return await _workOrderRepository.UpdateAsync(order, autoSave: true, cancellationToken: cancellationToken);
    }

    /// <summary>开工：首次报工后自动进入 InProgress（A9），Released → InProgress。</summary>
    public virtual async Task<WorkOrder> StartAsync(WorkOrder order, CancellationToken cancellationToken = default)
    {
        Check.NotNull(order, nameof(order));

        WorkOrderStateMachine.Transit(order, WorkOrderStatus.InProgress);
        return await _workOrderRepository.UpdateAsync(order, autoSave: true, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// 完工前置校验（需求文档 §7.3）：①领料全部核销；②实际产量 ≥ 计划产量 95%；
    /// ③路线下所有工序均已报工（未绑定路线时按整体报工处理，至少一条报工记录）。
    /// </summary>
    public virtual async Task EnsureCanCompleteAsync(WorkOrder order, CancellationToken cancellationToken = default)
    {
        Check.NotNull(order, nameof(order));

        // 状态校验先于业务前置校验：未进入 InProgress 时直接报状态非法流转，
        // 避免把"领料未核销/产量不足"这类前置条件问题暴露给尚未开工的工单。
        WorkOrderStateMachine.EnsureCanTransit(order, WorkOrderStatus.Completed);

        if (order.HasUnissuedMaterial())
        {
            var pending = order.Materials
                .Where(m => m.RemainingQty > 0m)
                .Select(m => m.MaterialId)
                .ToList();

            throw new BusinessException(MesDomainErrorCodes.WorkOrder.MaterialNotIssued)
                .WithData("workOrderId", order.Id)
                .WithData("pendingMaterialIds", string.Join(",", pending));
        }

        var threshold = Math.Round(order.PlannedQty * CompletionOutputThreshold, 4, MidpointRounding.AwayFromZero);
        if (order.ActualOutput < threshold)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.OutputBelowThreshold)
                .WithData("workOrderId", order.Id)
                .WithData("plannedQty", order.PlannedQty)
                .WithData("actualOutput", order.ActualOutput)
                .WithData("thresholdQty", threshold)
                .WithData("threshold", threshold)
                .WithData("thresholdRate", CompletionOutputThreshold);
        }

        var reportedStepIds = order.ReportedStepIds();

        if (order.RouteId.HasValue)
        {
            var route = await _processRouteRepository.FindAsync(
                order.RouteId.Value,
                includeDetails: true,
                cancellationToken: cancellationToken);

            if (route != null)
            {
                var missing = route.Steps
                    .Select(s => s.Id)
                    .Where(stepId => !reportedStepIds.Contains(stepId))
                    .ToList();

                if (missing.Count > 0)
                {
                    throw new BusinessException(MesDomainErrorCodes.WorkOrder.StepNotReported)
                        .WithData("workOrderId", order.Id)
                        .WithData("missingStepIds", string.Join(",", missing));
                }
            }
        }
        else if (order.Reports.Count == 0)
        {
            throw new BusinessException(MesDomainErrorCodes.WorkOrder.StepNotReported)
                .WithData("workOrderId", order.Id)
                .WithData("reason", "未绑定工艺路线且无整体报工记录");
        }

        WorkOrderStateMachine.EnsureCanTransit(order, WorkOrderStatus.Completed);
    }

    /// <summary>完工：InProgress → Completed（前置校验通过后）。</summary>
    public virtual async Task<WorkOrder> CompleteAsync(WorkOrder order, CancellationToken cancellationToken = default)
    {
        await EnsureCanCompleteAsync(order, cancellationToken);
        order.SetStatus(WorkOrderStatus.Completed);
        return await _workOrderRepository.UpdateAsync(order, autoSave: true, cancellationToken: cancellationToken);
    }

    /// <summary>归档：Completed → Closed。</summary>
    public virtual async Task<WorkOrder> CloseAsync(WorkOrder order, CancellationToken cancellationToken = default)
    {
        Check.NotNull(order, nameof(order));

        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Closed);
        return await _workOrderRepository.UpdateAsync(order, autoSave: true, cancellationToken: cancellationToken);
    }

    /// <summary>取消：仅 Created / Released 可取消，Completed 之后必须走冲销（T-WO-04）。</summary>
    public virtual async Task<WorkOrder> CancelAsync(WorkOrder order, CancellationToken cancellationToken = default)
    {
        Check.NotNull(order, nameof(order));

        WorkOrderStateMachine.Transit(order, WorkOrderStatus.Cancelled);
        return await _workOrderRepository.UpdateAsync(order, autoSave: true, cancellationToken: cancellationToken);
    }

    /// <summary>可直接下达的目标状态集合（供应用层按钮渲染）。</summary>
    public virtual IReadOnlyCollection<WorkOrderStatus> GetAllowedTargets(WorkOrder order)
    {
        Check.NotNull(order, nameof(order));
        return WorkOrderStateMachine.GetAllowedTargets(order.Status);
    }
}
