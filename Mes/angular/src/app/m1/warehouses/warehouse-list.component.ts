import { CommonModule } from '@angular/common';
import { MesPermissionDirective } from '../../core/mes-permission.directive';
import { Component, DestroyRef, OnInit, inject, ChangeDetectorRef } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, debounceTime, distinctUntilChanged, finalize } from 'rxjs';

import {
  WAREHOUSE_SORTABLE_FIELDS,
  CreateUpdateWarehouseDto,
  WarehouseDto,
  createEmptyWarehouse,
} from '../models/basic-data.model';
import {
  DEFAULT_PAGE_SIZE,
  MesApiError,
  PAGE_SIZE_OPTIONS,
  SortState,
  buildSorting,
} from '../models/common.model';
import { WarehouseService } from '../services/warehouse.service';

/**
 * 仓库维护页：分页、排序、筛选、增删改查，错误统一展示后端业务错误码。
 * 仅对接 API规范 §8.1.1 #6–#10 五个端点。
 */
@Component({
  selector: 'app-warehouse-list',
  imports: [CommonModule, FormsModule, MesPermissionDirective],
  templateUrl: './warehouse-list.component.html',
})
export class WarehouseListComponent implements OnInit {
  private readonly warehouseService = inject(WarehouseService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly filterInput$ = new Subject<string>();

  readonly sortableFields = WAREHOUSE_SORTABLE_FIELDS;
  readonly pageSizeOptions = PAGE_SIZE_OPTIONS;

  items: WarehouseDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = DEFAULT_PAGE_SIZE;
  filterText = '';
  parentFilter = '';
  isActiveFilter: '' | 'true' | 'false' = '';
  sort: SortState | null = { field: 'creationTime', direction: 'desc' };

  loading = false;
  error: MesApiError | null = null;
  notice: string | null = null;

  formOpen = false;
  formMode: 'create' | 'edit' = 'create';
  editingId: string | null = null;
  form: CreateUpdateWarehouseDto = createEmptyWarehouse();
  formError: MesApiError | null = null;
  fieldErrors: Record<string, string> = {};
  saving = false;

  confirmDeleteId: string | null = null;
  deleting = false;

  parentOptions: WarehouseDto[] = [];

  ngOnInit(): void {
    this.filterInput$
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe(value => {
        this.filterText = value;
        this.page = 1;
        this.load();
      });
    this.load();
    this.loadParentOptions();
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
    this.warehouseService
      .list({
        filter: this.filterText,
        sorting: buildSorting(this.sort),
        page: this.page,
        pageSize: this.pageSize,
        parentId: this.parentFilter || null,
        isActive: this.isActiveFilter === '' ? null : this.isActiveFilter === 'true',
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

  loadParentOptions(): void {
    this.warehouseService
      .options(100)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: list => (this.parentOptions = list),
        error: () => (this.parentOptions = []),
      });
  }

  onFilterInput(value: string): void {
    this.filterInput$.next(value ?? '');
  }

  onParentFilterChange(value: string): void {
    this.parentFilter = value;
    this.page = 1;
    this.load();
  }

  onIsActiveChange(value: '' | 'true' | 'false'): void {
    this.isActiveFilter = value;
    this.page = 1;
    this.load();
  }

  resetFilters(): void {
    this.filterText = '';
    this.parentFilter = '';
    this.isActiveFilter = '';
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
    this.formMode = 'create';
    this.editingId = null;
    this.form = createEmptyWarehouse();
    this.formError = null;
    this.fieldErrors = {};
    this.error = null;
    this.notice = null;
    this.confirmDeleteId = null;
    this.formOpen = true;
    this.loadParentOptions();
  }

  openEdit(item: WarehouseDto): void {
    this.formMode = 'edit';
    this.editingId = item.id;
    this.formError = null;
    this.fieldErrors = {};
    this.error = null;
    this.notice = null;
    this.confirmDeleteId = null;
    this.form = {
      code: item.code,
      name: item.name,
      parentId: item.parentId,
      location: item.location,
      isActive: item.isActive,
    };
    this.formOpen = true;

    this.warehouseService
      .get(item.id)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: detail => {
          if (this.editingId !== detail.id) {
            return;
          }
          this.form = {
            code: detail.code,
            name: detail.name,
            parentId: detail.parentId,
            location: detail.location,
            isActive: detail.isActive,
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

    const payload: CreateUpdateWarehouseDto = {
      code: (this.form.code ?? '').trim(),
      name: (this.form.name ?? '').trim(),
      parentId: this.form.parentId || null,
      location: this.form.location && this.form.location.trim() ? this.form.location.trim() : null,
      isActive: this.form.isActive,
    };

    const request$ =
      this.formMode === 'create' || !this.editingId
        ? this.warehouseService.create(payload)
        : this.warehouseService.update(this.editingId, payload);

    request$.pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh())).subscribe({
      next: saved => {
        this.saving = false;
        this.formOpen = false;
        this.editingId = null;
        this.notice = this.formMode === 'create' ? `已新增仓库 ${saved.code}` : `已保存仓库 ${saved.code}`;
        this.load();
        this.loadParentOptions();
      },
      error: (err: MesApiError) => {
        this.saving = false;
        this.formError = err;
      },
    });
  }

  askDelete(item: WarehouseDto): void {
    this.confirmDeleteId = item.id;
    this.notice = null;
    this.error = null;
  }

  cancelDelete(): void {
    this.confirmDeleteId = null;
  }

  confirmDelete(item: WarehouseDto): void {
    if (this.deleting) {
      return;
    }
    this.deleting = true;
    this.error = null;
    this.warehouseService
      .delete(item.id)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: () => {
          this.deleting = false;
          this.confirmDeleteId = null;
          this.notice = `已删除仓库 ${item.code}`;
          if (this.items.length === 1 && this.page > 1) {
            this.page -= 1;
          }
          this.load();
          this.loadParentOptions();
        },
        error: (err: MesApiError) => {
          this.deleting = false;
          this.confirmDeleteId = null;
          this.error = err;
        },
      });
  }

  /** 必填字段变更：写入表单并清除该字段的校验提示 */
  setRequiredField(field: 'code' | 'name', value: string): void {
    this.form[field] = value;
    if (this.fieldErrors[field]) {
      const next = { ...this.fieldErrors };
      delete next[field];
      this.fieldErrors = next;
    }
  }

  private validateForm(): boolean {
    const errors: Record<string, string> = {};
    if (!(this.form.code ?? '').trim()) {
      errors['code'] = '仓库编码不能为空';
    }
    if (!(this.form.name ?? '').trim()) {
      errors['name'] = '仓库名称不能为空';
    }
    this.fieldErrors = errors;
    return Object.keys(errors).length === 0;
  }

  errorLabel(err: MesApiError): string {
    return err.message || err.code || `HTTP ${err.status}`;
  }

  warehouseLabel(id: string | null): string {
    if (!id) {
      return '—';
    }
    const hit = this.parentOptions.find(item => item.id === id);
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
