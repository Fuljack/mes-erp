import { CommonModule } from '@angular/common';
import { MesPermissionDirective } from '../../core/mes-permission.directive';
import { Component, DestroyRef, OnInit, inject, ChangeDetectorRef } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, debounceTime, distinctUntilChanged, finalize } from 'rxjs';

import {
  PROCESS_ROUTE_SORTABLE_FIELDS,
  CreateProcessStepDto,
  CreateUpdateProcessRouteDto,
  ProcessRouteDto,
  ProcessStepDto,
  createEmptyProcessRoute,
  createEmptyProcessStep,
} from '../models/basic-data.model';
import {
  DEFAULT_PAGE_SIZE,
  MesApiError,
  PAGE_SIZE_OPTIONS,
  SortState,
  buildSorting,
} from '../models/common.model';
import { MaterialDto } from '../models/material.model';
import { MaterialService } from '../services/material.service';
import { ProcessRouteService } from '../services/process-route.service';

/**
 * 工艺路线定义页：路线增删改查 + 工序子表（查询 / 追加）。
 * 工序按 D13/D3 收敛到 /api/app/process-routes/{id}/steps，冻结契约仅提供查询与追加两个端点。
 */
@Component({
  selector: 'app-process-route-list',
  imports: [CommonModule, FormsModule, MesPermissionDirective],
  templateUrl: './process-route-list.component.html',
})
export class ProcessRouteListComponent implements OnInit {
  private readonly routeService = inject(ProcessRouteService);
  private readonly materialService = inject(MaterialService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly filterInput$ = new Subject<string>();

  readonly sortableFields = PROCESS_ROUTE_SORTABLE_FIELDS;
  readonly pageSizeOptions = PAGE_SIZE_OPTIONS;

  items: ProcessRouteDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = DEFAULT_PAGE_SIZE;
  filterText = '';
  materialFilter = '';
  sort: SortState | null = { field: 'creationTime', direction: 'desc' };

  loading = false;
  error: MesApiError | null = null;
  notice: string | null = null;

  formOpen = false;
  formMode: 'create' | 'edit' = 'create';
  editingId: string | null = null;
  form: CreateUpdateProcessRouteDto = createEmptyProcessRoute();
  formError: MesApiError | null = null;
  fieldErrors: Record<string, string> = {};
  saving = false;

  confirmDeleteId: string | null = null;
  deleting = false;

  materialOptions: MaterialDto[] = [];

  expandedRouteId: string | null = null;
  steps: ProcessStepDto[] = [];
  stepsLoading = false;
  stepsError: MesApiError | null = null;

  stepForm: CreateProcessStepDto = createEmptyProcessStep();
  stepFormError: MesApiError | null = null;
  stepSaving = false;

  ngOnInit(): void {
    this.filterInput$
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe(value => {
        this.filterText = value;
        this.page = 1;
        this.load();
      });
    this.load();
    this.loadMaterialOptions();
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
    this.routeService
      .list({
        filter: this.filterText,
        sorting: buildSorting(this.sort),
        page: this.page,
        pageSize: this.pageSize,
        productMaterialId: this.materialFilter || null,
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
      .options(null, 100)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: list => (this.materialOptions = list),
        error: () => (this.materialOptions = []),
      });
  }

  onFilterInput(value: string): void {
    this.filterInput$.next(value ?? '');
  }

  onMaterialFilterChange(value: string): void {
    this.materialFilter = value;
    this.page = 1;
    this.load();
  }

  resetFilters(): void {
    this.filterText = '';
    this.materialFilter = '';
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
    this.expandedRouteId = null;
    this.load();
  }

  changePageSize(size: string | number): void {
    this.pageSize = Number(size) || DEFAULT_PAGE_SIZE;
    this.page = 1;
    this.expandedRouteId = null;
    this.load();
  }

  openCreate(): void {
    this.formMode = 'create';
    this.editingId = null;
    this.form = createEmptyProcessRoute();
    this.formError = null;
    this.fieldErrors = {};
    this.error = null;
    this.notice = null;
    this.confirmDeleteId = null;
    this.formOpen = true;
    if (!this.materialOptions.length) {
      this.loadMaterialOptions();
    }
  }

  openEdit(item: ProcessRouteDto): void {
    this.formMode = 'edit';
    this.editingId = item.id;
    this.formError = null;
    this.fieldErrors = {};
    this.error = null;
    this.notice = null;
    this.confirmDeleteId = null;
    this.form = {
      productMaterialId: item.productMaterialId,
      name: item.name,
      description: item.description,
    };
    this.formOpen = true;

    this.routeService
      .get(item.id)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: detail => {
          if (this.editingId !== detail.id) {
            return;
          }
          this.form = {
            productMaterialId: detail.productMaterialId,
            name: detail.name,
            description: detail.description,
          };
        },
        error: (err: MesApiError) => {
          this.formError = err;
          this.formOpen = false;
        },
      });
  }

  cancelForm(): void {
    this.formOpen = false;
    this.editingId = null;
    this.formError = null;
  }

  save(): void {
    if (this.saving) {
      return;
    }
    // 与物料页同源：必填项留空时前端拦截并标红，不发起请求。
    if (!this.validateForm()) {
      this.formError = null;
      return;
    }
    this.saving = true;
    this.formError = null;

    const payload: CreateUpdateProcessRouteDto = {
      productMaterialId: this.form.productMaterialId || null,
      name: (this.form.name ?? '').trim(),
      description: this.form.description && this.form.description.trim() ? this.form.description.trim() : null,
    };

    const request$ =
      this.formMode === 'create' || !this.editingId
        ? this.routeService.create(payload)
        : this.routeService.update(this.editingId, payload);

    request$.pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh())).subscribe({
      next: saved => {
        this.saving = false;
        this.formOpen = false;
        this.editingId = null;
        this.notice = this.formMode === 'create' ? `已新增工艺路线 ${saved.name}` : `已保存工艺路线 ${saved.name}`;
        this.load();
      },
      error: (err: MesApiError) => {
        this.saving = false;
        this.formError = err;
      },
    });
  }

  askDelete(item: ProcessRouteDto): void {
    this.confirmDeleteId = item.id;
    this.notice = null;
    this.error = null;
  }

  cancelDelete(): void {
    this.confirmDeleteId = null;
  }

  confirmDelete(item: ProcessRouteDto): void {
    if (this.deleting) {
      return;
    }
    this.deleting = true;
    this.error = null;
    this.routeService
      .delete(item.id)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: () => {
          this.deleting = false;
          this.confirmDeleteId = null;
          this.notice = `已删除工艺路线 ${item.name}`;
          if (this.expandedRouteId === item.id) {
            this.expandedRouteId = null;
            this.steps = [];
          }
          if (this.items.length === 1 && this.page > 1) {
            this.page -= 1;
          }
          this.load();
        },
        error: (err: MesApiError) => {
          this.deleting = false;
          this.confirmDeleteId = null;
          this.error = err;
        },
      });
  }

  /** 展开 / 收起工序子表 */
  toggleSteps(route: ProcessRouteDto): void {
    if (this.expandedRouteId === route.id) {
      this.expandedRouteId = null;
      this.steps = [];
      this.stepsError = null;
      this.stepFormError = null;
      return;
    }
    this.expandedRouteId = route.id;
    this.steps = [];
    this.stepsError = null;
    this.stepFormError = null;
    this.stepForm = createEmptyProcessStep();
    this.loadSteps(route.id);
  }

  loadSteps(routeId: string): void {
    this.stepsLoading = true;
    this.stepsError = null;
    this.routeService
      .getSteps(routeId)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: list => {
          if (this.expandedRouteId !== routeId) {
            return;
          }
          this.steps = list ?? [];
          this.stepsLoading = false;
        },
        error: (err: MesApiError) => {
          this.steps = [];
          this.stepsError = err;
          this.stepsLoading = false;
        },
      });
  }

  /** 追加工序：序号留空时由服务端取当前最大序号 +1（D15） */
  addStep(): void {
    if (this.stepSaving || !this.expandedRouteId) {
      return;
    }
    const routeId = this.expandedRouteId;
    this.stepSaving = true;
    this.stepFormError = null;

    const payload: CreateProcessStepDto = {
      sequenceNo:
        this.stepForm.sequenceNo === null || this.stepForm.sequenceNo === undefined
          ? null
          : Number(this.stepForm.sequenceNo),
      stepName: (this.stepForm.stepName ?? '').trim(),
      standardHours:
        this.stepForm.standardHours === null || this.stepForm.standardHours === undefined
          ? null
          : Number(this.stepForm.standardHours),
    };

    this.routeService
      .createStep(routeId, payload)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: created => {
          this.stepSaving = false;
          this.stepForm = createEmptyProcessStep();
          this.notice = `已追加工序 #${created.sequenceNo} ${created.stepName}`;
          this.loadSteps(routeId);
        },
        error: (err: MesApiError) => {
          this.stepSaving = false;
          this.stepFormError = err;
        },
      });
  }

  /** 必填字段变更：写入表单并清除该字段的校验提示 */
  setRequiredField(field: 'productMaterialId' | 'name', value: string | null): void {
    if (field === 'productMaterialId') {
      this.form.productMaterialId = value || null;
    } else {
      this.form.name = value ?? '';
    }
    if (this.fieldErrors[field]) {
      const next = { ...this.fieldErrors };
      delete next[field];
      this.fieldErrors = next;
    }
  }

  private validateForm(): boolean {
    const errors: Record<string, string> = {};
    if (!this.form.productMaterialId) {
      errors['productMaterialId'] = '请选择产品物料';
    }
    if (!(this.form.name ?? '').trim()) {
      errors['name'] = '路线名称不能为空';
    }
    this.fieldErrors = errors;
    return Object.keys(errors).length === 0;
  }

  errorLabel(err: MesApiError): string {
    return err.message || err.code || `HTTP ${err.status}`;
  }

  materialLabel(id: string | null): string {
    if (!id) {
      return '—';
    }
    const hit = this.materialOptions.find(item => item.id === id);
    return hit ? `${hit.code} · ${hit.name}` : id.substring(0, 8);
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
