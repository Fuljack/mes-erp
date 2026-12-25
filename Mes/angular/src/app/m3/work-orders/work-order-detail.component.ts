import { CommonModule } from '@angular/common';
import { MesPermissionDirective } from '../../core/mes-permission.directive';
import { ChangeDetectorRef, Component, DestroyRef, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { finalize } from 'rxjs';

import { ProcessStepDto } from '../../m1/models/basic-data.model';
import { MesApiError } from '../../m1/models/common.model';
import { ProcessRouteService } from '../../m1/services/process-route.service';
import {
  IssueWorkOrderItemDto,
  ReportWorkOrderDto,
  WorkOrderDto,
  WorkOrderMaterialDto,
  WorkOrderStatus,
  canCancel,
  canClose,
  canComplete,
  canIssue,
  canRelease,
  canReport,
  clampPercent,
  isTerminalStatus,
  workOrderStatusBadge,
  workOrderStatusLabel,
} from '../models/work-order.model';
import { WorkOrderService } from '../services/work-order.service';
import { WorkOrderReportDialogComponent } from './work-order-report-dialog.component';

type DetailTab = 'info' | 'materials' | 'reports';
type DetailAction = 'release' | 'cancel' | 'issue' | 'complete' | 'close';

/**
 * 工单详情页（M3-S5）：基本信息 + 领料明细 + 报工记录三个页签，
 * 并承载领料确认、报工弹窗、完工、归档、下达、作废六类动作。
 */
@Component({
  selector: 'app-work-order-detail',
  imports: [CommonModule, FormsModule, RouterLink, WorkOrderReportDialogComponent, MesPermissionDirective],
  templateUrl: './work-order-detail.component.html',
})
export class WorkOrderDetailComponent implements OnInit {
  private readonly workOrderService = inject(WorkOrderService);
  private readonly routeService = inject(ProcessRouteService);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);

  orderId = '';
  order: WorkOrderDto | null = null;
  steps: ProcessStepDto[] = [];
  tab: DetailTab = 'info';

  loading = false;
  error: MesApiError | null = null;
  notice: string | null = null;
  actionError: MesApiError | null = null;

  runningAction: DetailAction | null = null;
  confirmCancel = false;

  /** 本次领料输入：物料 ID → 数量 */
  issueInput: Record<string, number> = {};
  issueError: MesApiError | null = null;

  reportOpen = false;
  reportSaving = false;
  reportError: MesApiError | null = null;

  ngOnInit(): void {
    this.orderId = this.route.snapshot.paramMap.get('id') ?? '';
    this.load();
  }

  load(): void {
    if (!this.orderId) {
      this.error = { code: 'Mes:WorkOrder:NotFound', message: '缺少工单 ID，请从工单列表进入详情页' } as MesApiError;
      return;
    }
    this.loading = true;
    this.error = null;
    this.workOrderService
      .get(this.orderId)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: order => {
          this.order = order;
          this.loading = false;
          this.resetIssueInput(order.materials);
          this.loadSteps(order.routeId);
        },
        error: (err: MesApiError) => {
          this.order = null;
          this.error = err;
          this.loading = false;
        },
      });
  }

  loadSteps(routeId: string | null): void {
    if (!routeId) {
      this.steps = [];
      return;
    }
    this.routeService
      .getSteps(routeId)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: steps => (this.steps = steps ?? []),
        error: () => (this.steps = []),
      });
  }

  switchTab(tab: DetailTab): void {
    this.tab = tab;
    this.actionError = null;
  }

  /** 领料数量输入，限制在 (0, remainingQty] 之间，留空视为不领 */
  onIssueInputChange(material: WorkOrderMaterialDto, value: string | number): void {
    const next = Number(value);
    if (!Number.isFinite(next) || next <= 0) {
      const copy = { ...this.issueInput };
      delete copy[material.materialId];
      this.issueInput = copy;
      return;
    }
    this.issueInput = { ...this.issueInput, [material.materialId]: next };
  }

  issueValue(material: WorkOrderMaterialDto): number | null {
    const value = this.issueInput[material.materialId];
    return typeof value === 'number' ? value : null;
  }

  fillRemaining(material: WorkOrderMaterialDto): void {
    this.issueInput = { ...this.issueInput, [material.materialId]: material.remainingQty };
  }

  fillAllRemaining(): void {
    if (!this.order) {
      return;
    }
    const next: Record<string, number> = {};
    (this.order.materials ?? []).forEach(material => {
      if (material.remainingQty > 0) {
        next[material.materialId] = material.remainingQty;
      }
    });
    this.issueInput = next;
  }

  get pendingIssueCount(): number {
    return Object.keys(this.issueInput).length;
  }

  get issuedAmount(): number {
    return (this.order?.materials ?? []).reduce((sum, material) => sum + material.issuedQty, 0);
  }

  get requiredAmount(): number {
    return (this.order?.materials ?? []).reduce((sum, material) => sum + material.requiredQty, 0);
  }

  get issuedPercent(): number {
    const required = this.requiredAmount;
    if (!required) {
      return 0;
    }
    return clampPercent((this.issuedAmount / required) * 100);
  }

  submitIssue(): void {
    if (!this.order || this.runningAction) {
      return;
    }
    const items: IssueWorkOrderItemDto[] = Object.keys(this.issueInput).map(materialId => ({
      materialId,
      issuedQty: this.issueInput[materialId],
    }));

    this.issueError = null;
    this.actionError = null;
    this.notice = null;

    if (!items.length) {
      this.issueError = {
        code: 'Mes:WorkOrder:IssueItemsRequired',
        message: '请至少填写一条领料数量后提交',
      } as MesApiError;
      return;
    }

    const illegal = items.find(item => {
      const line = (this.order?.materials ?? []).find(material => material.materialId === item.materialId);
      return !line || item.issuedQty <= 0 || item.issuedQty > line.remainingQty;
    });
    if (illegal) {
      this.issueError = {
        code: 'Mes:WorkOrder:IssueQtyInvalid',
        message: '领料数量必须大于 0 且不超过待领数量',
      } as MesApiError;
      return;
    }

    this.runAction('issue', () =>
      this.workOrderService.issue(this.orderId, { items }).pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.refresh()),
      ),
      updated => {
        this.issueInput = {};
        // 领料只累加数量，不触发状态流转，刷新后领料与库存视图同步
        this.order = updated;
        return `领料已确认：本次 ${items.length} 条，累计已领占应领 ${this.issuedPercent}%`;
      },
      err => (this.issueError = err),
    );
  }

  runStatusAction(action: 'release' | 'cancel' | 'complete' | 'close'): void {
    if (!this.order || this.runningAction) {
      return;
    }
    this.confirmCancel = false;
    const request$ =
      action === 'release'
        ? this.workOrderService.release(this.orderId)
        : action === 'cancel'
          ? this.workOrderService.cancel(this.orderId)
          : action === 'complete'
            ? this.workOrderService.complete(this.orderId)
            : this.workOrderService.close(this.orderId);

    const labels: Record<string, string> = {
      release: '已下达',
      cancel: '已作废',
      complete: '已完工并生成入库记录',
      close: '已归档',
    };

    this.runAction(
      action,
      () => request$.pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh())),
      updated => {
        this.order = updated;
        this.resetIssueInput(updated.materials);
        return `工单 ${updated.orderNo} ${labels[action]}，当前状态 ${workOrderStatusLabel(updated.status)}`;
      },
    );
  }

  openReport(): void {
    this.reportError = null;
    this.reportOpen = true;
  }

  closeReport(): void {
    if (this.reportSaving) {
      return;
    }
    this.reportOpen = false;
  }

  submitReport(payload: ReportWorkOrderDto): void {
    if (!this.order || this.reportSaving) {
      return;
    }
    this.reportSaving = true;
    this.reportError = null;
    this.actionError = null;
    this.notice = null;

    this.workOrderService
      .report(this.orderId, payload)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: updated => {
          this.reportSaving = false;
          this.reportOpen = false;
          const stepLabel = payload.stepId
            ? this.steps.find(step => step.id === payload.stepId)?.stepName ?? '所选工序'
            : '整体报工';
          this.order = updated;
          this.resetIssueInput(updated.materials);
          this.notice = `报工成功（${stepLabel}）：合格 ${payload.qualifiedQty}，累计产出 ${updated.actualOutput} / ${updated.plannedQty}，当前状态 ${workOrderStatusLabel(updated.status)}`;
        },
        error: (err: MesApiError) => {
          this.reportSaving = false;
          this.reportError = err;
        },
      });
  }

  askCancel(): void {
    this.confirmCancel = true;
    this.actionError = null;
    this.notice = null;
  }

  dismissCancel(): void {
    this.confirmCancel = false;
  }

  canReleaseOrder(): boolean {
    return !!this.order && canRelease(this.order.status);
  }

  canCancelOrder(): boolean {
    return !!this.order && canCancel(this.order.status);
  }

  canIssueOrder(): boolean {
    return !!this.order && canIssue(this.order.status);
  }

  canReportOrder(): boolean {
    return !!this.order && canReport(this.order.status);
  }

  canCompleteOrder(): boolean {
    return !!this.order && canComplete(this.order.status);
  }

  canCloseOrder(): boolean {
    return !!this.order && canClose(this.order.status);
  }

  isTerminal(): boolean {
    return !!this.order && isTerminalStatus(this.order.status);
  }

  statusText(status: WorkOrderStatus): string {
    return workOrderStatusLabel(status);
  }

  statusClass(status: WorkOrderStatus): string {
    return workOrderStatusBadge(status);
  }

  progressWidth(): number {
    return this.order ? clampPercent(this.order.progressPercent) : 0;
  }

  /** 工序是否已报工：按 stepId 精确匹配，避免同名工序误判 */
  isStepReported(stepId: string): boolean {
    return (this.order?.reports ?? []).some(report => report.stepId === stepId);
  }

  canSubmitComplete(): boolean {
    return this.canCompleteOrder();
  }

  errorLabel(err: MesApiError): string {
    return err.message || err.code || `HTTP ${err.status}`;
  }

  private runAction(
    action: DetailAction,
    requestFactory: () => ReturnType<WorkOrderService['get']>,
    onSuccess: (updated: WorkOrderDto) => string,
    onError?: (err: MesApiError) => void,
  ): void {
    this.runningAction = action;
    this.actionError = null;
    this.notice = null;

    requestFactory().subscribe({
      next: updated => {
        this.runningAction = null;
        this.notice = onSuccess(updated);
      },
      error: (err: MesApiError) => {
        this.runningAction = null;
        if (onError) {
          onError(err);
        } else {
          this.actionError = err;
        }
      },
    });
  }

  private resetIssueInput(materials: WorkOrderMaterialDto[] | null | undefined): void {
    const next: Record<string, number> = {};
    (materials ?? []).forEach(material => {
      if (material.remainingQty > 0) {
        next[material.materialId] = material.remainingQty;
      }
    });
    this.issueInput = next;
  }

  /** 兜底刷新视图：兼容无 Zone 的变更检测调度 */
  private refresh(): void {
    try {
      this.cdr.detectChanges();
    } catch {
      // 视图已销毁或正处于检测周期内，交由下一轮检测处理
    }
  }
}
