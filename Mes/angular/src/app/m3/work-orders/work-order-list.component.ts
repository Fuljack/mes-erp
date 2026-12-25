import { CommonModule } from '@angular/common';
import { MesPermissionDirective } from '../../core/mes-permission.directive';
import { ChangeDetectorRef, Component, DestroyRef, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, debounceTime, distinctUntilChanged, finalize } from 'rxjs';

import {
  DEFAULT_PAGE_SIZE,
  MesApiError,
  PAGE_SIZE_OPTIONS,
  SortState,
  buildSorting,
} from '../../m1/models/common.model';
import { ProcessRouteDto, ProductionLineDto } from '../../m1/models/basic-data.model';
import { MaterialDto } from '../../m1/models/material.model';
import { MaterialService } from '../../m1/services/material.service';
import { ProcessRouteService } from '../../m1/services/process-route.service';
import { ProductionLineService } from '../../m1/services/production-line.service';
import {
  CreateWorkOrderDto,
  WORK_ORDER_SORTABLE_FIELDS,
  WORK_ORDER_STATUS_OPTIONS,
  WorkOrderDto,
  WorkOrderStatus,
  canCancel,
  canRelease,
  clampPercent,
  createEmptyWorkOrder,
  fromDateInputValue,
  workOrderStatusBadge,
  workOrderStatusLabel,
} from '../models/work-order.model';
import { WorkOrderService } from '../services/work-order.service';

type StatusAction = 'release' | 'cancel';

/**
 * 工单列表页（M3-S5）：状态筛选 + 分页排序 + 建单 / 下达 / 作废。
 * 领料、报工、完工、归档在详情页（/m3/work-orders/:id）执行。
 */
@Component({
  selector: 'app-work-order-list',
  imports: [CommonModule, FormsModule, RouterLink, MesPermissionDirective],
  templateUrl: './work-order-list.component.html',
})
export class WorkOrderListComponent implements OnInit {
  private readonly workOrderService = inject(WorkOrderService);
  private readonly materialService = inject(MaterialService);
  private readonly lineService = inject(ProductionLineService);
  private readonly routeService = inject(ProcessRouteService);
  private readonly activatedRoute = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly filterInput$ = new Subject<string>();

  readonly sortableFields = WORK_ORDER_SORTABLE_FIELDS;
  readonly pageSizeOptions = PAGE_SIZE_OPTIONS;
  readonly statusOptions = WORK_ORDER_STATUS_OPTIONS;

  items: WorkOrderDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = DEFAULT_PAGE_SIZE;
  filterText = '';
  statusFilter = '' as WorkOrderStatus | '';
  lineFilter = '';
  dateFrom = '';
  dateTo = '';
  sort: SortState | null = { field: 'creationTime', direction: 'desc' };

  loading = false;
  error: MesApiError | null = null;
  /** 操作类错误（下达 / 作废）：独立存放，避免被随后的列表刷新清空 */
  actionError: MesApiError | null = null;
  notice: string | null = null;

  formOpen = false;
  form: CreateWorkOrderDto = createEmptyWorkOrder();
  formStartDate = '';
  formEndDate = '';
  formError: MesApiError | null = null;
  fieldErrors: Record<string, string> = {};
  saving = false;

  confirmCancelId: string | null = null;
  runningActionId: string | null = null;

  materialOptions: MaterialDto[] = [];
  lineOptions: ProductionLineDto[] = [];
  routeOptions: ProcessRouteDto[] = [];

  ngOnInit(): void {
    // 支持从库存流水按关联单号跳转进来（M4-S7 A5）：?filter=WO...
    const initialFilter = this.activatedRoute.snapshot.queryParamMap.get('filter');
    if (initialFilter) {
      this.filterText = initialFilter;
    }
    this.filterInput$
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroyRef))
      .subscribe(value => {
        this.filterText = value;
        this.page = 1;
        this.load();
      });
    this.load();
    this.loadMaterialOptions();
    this.loadLineOptions();
  }

  get totalPages(): number {
    return Math.max(1, Math.ceil(this.totalCount / this.pageSize));
  }

  get rangeStart(): number {
    return this.totalCount === 0 ? 0 : (this.page - 1) * this.pageSize + 1;
  }

  get rangeEnd(): number {
    return Math.min(this.page * this.pageSize, this.totalCount);
  }

  load(): void {
    this.loading = true;
    this.error = null;
    this.workOrderService
      .list({
        filter: this.filterText,
        sorting: buildSorting(this.sort),
        page: this.page,
        pageSize: this.pageSize,
        status: this.statusFilter || null,
        lineId: this.lineFilter || null,
        plannedStartDateFrom: fromDateInputValue(this.dateFrom),
        plannedStartDateTo: fromDateInputValue(this.dateTo),
      })
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: result => {
          this.items = result.items ?? [];
          this.totalCount = result.totalCount ?? 0;
          this.page = result.page ?? this.page;
          this.loading = false;
        },
        error: (err: MesApiError) => {
          this.items = [];
          this.totalCount = 0;
          this.error = err;
          this.loading = false;
        },
      });
  }

  loadMaterialOptions(): void {
    this.materialService
      .options(null, 200)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: list => (this.materialOptions = list),
        error: () => (this.materialOptions = []),
      });
  }

  loadLineOptions(): void {
    this.lineService
      .list({ page: 1, pageSize: 200 })
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: result => (this.lineOptions = result.items ?? []),
        error: () => (this.lineOptions = []),
      });
  }

  /** 工艺路线按产品过滤：建单时路线应为该产品的路线 */
  loadRouteOptions(productMaterialId: string | null): void {
    if (!productMaterialId) {
      this.routeOptions = [];
      return;
    }
    this.routeService
      .list({ page: 1, pageSize: 200, productMaterialId })
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: result => (this.routeOptions = result.items ?? []),
        error: () => (this.routeOptions = []),
      });
  }

  onFilterInput(value: string): void {
    this.filterInput$.next(value ?? '');
  }

  onStatusChange(value: string): void {
    this.statusFilter = (value || '') as WorkOrderStatus | '';
    this.page = 1;
    this.load();
  }

  onLineChange(value: string): void {
    this.lineFilter = value || '';
    this.page = 1;
    this.load();
  }

  onDateFromChange(value: string): void {
    this.dateFrom = value || '';
    this.page = 1;
    this.load();
  }

  onDateToChange(value: string): void {
    this.dateTo = value || '';
    this.page = 1;
    this.load();
  }

  resetFilters(): void {
    this.filterText = '';
    this.statusFilter = '';
    this.lineFilter = '';
    this.dateFrom = '';
    this.dateTo = '';
    this.sort = { field: 'creationTime', direction: 'desc' };
    this.page = 1;
    this.load();
  }

  toggleSort(field: string): void {
    if (this.sortableFields.indexOf(field) < 0) {
      return;
    }
    this.sort =
      this.sort && this.sort.field === field
        ? { field, direction: this.sort.direction === 'asc' ? 'desc' : 'asc' }
        : { field, direction: 'asc' };
    this.page = 1;
    this.load();
  }

  sortIndicator(field: string): string {
    if (!this.sort || this.sort.field !== field) {
      return '';
    }
    return this.sort.direction === 'asc' ? '▲' : '▼';
  }

  goToPage(page: number): void {
    const target = Math.min(Math.max(1, page), this.totalPages);
    if (target === this.page) {
      return;
    }
    this.page = target;
    this.load();
  }

  changePageSize(size: string | number): void {
    this.pageSize = Number(size) || DEFAULT_PAGE_SIZE;
    this.page = 1;
    this.load();
  }

  openCreate(): void {
    this.form = createEmptyWorkOrder();
    this.formStartDate = '';
    this.formEndDate = '';
    this.routeOptions = [];
    this.formError = null;
    this.fieldErrors = {};
    this.error = null;
    this.notice = null;
    this.confirmCancelId = null;
    this.formOpen = true;
    if (!this.materialOptions.length) {
      this.loadMaterialOptions();
    }
    if (!this.lineOptions.length) {
      this.loadLineOptions();
    }
  }

  cancelForm(): void {
    this.formOpen = false;
    this.formError = null;
  }

  save(): void {
    if (this.saving) {
      return;
    }
    if (!this.validateForm()) {
      this.formError = null;
      return;
    }
    this.saving = true;
    this.formError = null;

    const orderNo = (this.form.orderNo ?? '').trim();
    const payload: CreateWorkOrderDto = {
      productMaterialId: this.form.productMaterialId,
      plannedQty: Number(this.form.plannedQty),
      plannedStartDate: fromDateInputValue(this.formStartDate) ?? '',
      plannedEndDate: fromDateInputValue(this.formEndDate) ?? '',
      routeId: this.form.routeId || null,
      assignedLineId: this.form.assignedLineId || null,
      orderNo: orderNo ? orderNo : null,
    };

    this.workOrderService
      .create(payload)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: saved => {
          this.saving = false;
          this.formOpen = false;
          this.notice = `已创建工单 ${saved.orderNo}，领料明细 ${saved.materialCount} 条，状态 ${workOrderStatusLabel(saved.status)}`;
          this.page = 1;
          this.load();
        },
        error: (err: MesApiError) => {
          this.saving = false;
          this.formError = err;
        },
      });
  }

  onFormProductChange(value: string): void {
    this.form.productMaterialId = value || '';
    this.form.routeId = null;
    if (this.fieldErrors['productMaterialId']) {
      const next = { ...this.fieldErrors };
      delete next['productMaterialId'];
      this.fieldErrors = next;
    }
    this.loadRouteOptions(this.form.productMaterialId || null);
  }

  onFormQtyChange(value: string | number): void {
    this.form.plannedQty = Number(value);
    if (this.fieldErrors['plannedQty']) {
      const next = { ...this.fieldErrors };
      delete next['plannedQty'];
      this.fieldErrors = next;
    }
  }

  onFormStartChange(value: string): void {
    this.formStartDate = value || '';
    if (this.fieldErrors['plannedStartDate']) {
      const next = { ...this.fieldErrors };
      delete next['plannedStartDate'];
      this.fieldErrors = next;
    }
  }

  onFormEndChange(value: string): void {
    this.formEndDate = value || '';
    if (this.fieldErrors['plannedEndDate']) {
      const next = { ...this.fieldErrors };
      delete next['plannedEndDate'];
      this.fieldErrors = next;
    }
  }

  askCancel(item: WorkOrderDto): void {
    this.confirmCancelId = item.id;
    this.notice = null;
    this.error = null;
    this.actionError = null;
  }

  dismissCancel(): void {
    this.confirmCancelId = null;
  }

  /** 状态流转：release / cancel */
  runStatusAction(item: WorkOrderDto, action: StatusAction): void {
    if (this.runningActionId) {
      return;
    }
    this.runningActionId = item.id;
    this.actionError = null;
    this.notice = null;
    this.confirmCancelId = null;

    const request$ =
      action === 'release' ? this.workOrderService.release(item.id) : this.workOrderService.cancel(item.id);

    request$.pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh())).subscribe({
      next: updated => {
        this.runningActionId = null;
        this.notice = `工单 ${updated.orderNo} 已${action === 'release' ? '下达' : '作废'}，当前状态 ${workOrderStatusLabel(updated.status)}`;
        this.load();
      },
      error: (err: MesApiError) => {
        this.runningActionId = null;
        this.actionError = err;
        this.load();
      },
    });
  }

  canReleaseOrder(item: WorkOrderDto): boolean {
    return canRelease(item.status);
  }

  canCancelOrder(item: WorkOrderDto): boolean {
    return canCancel(item.status);
  }

  statusText(status: WorkOrderStatus): string {
    return workOrderStatusLabel(status);
  }

  statusClass(status: WorkOrderStatus): string {
    return workOrderStatusBadge(status);
  }

  progressWidth(item: WorkOrderDto): number {
    return clampPercent(item.progressPercent);
  }

  materialLabel(id: string | null): string {
    if (!id) {
      return '—';
    }
    const hit = this.materialOptions.find(item => item.id === id);
    return hit ? `${hit.code} · ${hit.name}` : id.substring(0, 8);
  }

  errorLabel(err: MesApiError): string {
    return err.message || err.code || `HTTP ${err.status}`;
  }

  private validateForm(): boolean {
    const errors: Record<string, string> = {};
    if (!this.form.productMaterialId) {
      errors['productMaterialId'] = '请选择产品物料';
    }
    const qty = Number(this.form.plannedQty);
    if (!Number.isFinite(qty) || qty <= 0) {
      errors['plannedQty'] = '计划产量必须大于 0';
    }
    if (!this.formStartDate) {
      errors['plannedStartDate'] = '请选择计划开始日期';
    }
    if (!this.formEndDate) {
      errors['plannedEndDate'] = '请选择计划结束日期';
    } else if (this.formStartDate && this.formEndDate < this.formStartDate) {
      errors['plannedEndDate'] = '计划结束日期不得早于计划开始日期';
    }
    this.fieldErrors = errors;
    return Object.keys(errors).length === 0;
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
