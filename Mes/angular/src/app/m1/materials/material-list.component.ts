import { CommonModule } from '@angular/common';
import { Component, DestroyRef, OnInit, inject, ChangeDetectorRef } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, debounceTime, distinctUntilChanged, finalize } from 'rxjs';

import {
  MATERIAL_CATEGORY_OPTIONS,
  MATERIAL_SORTABLE_FIELDS,
  CreateUpdateMaterialDto,
  MaterialCategory,
  MaterialDto,
  createEmptyMaterial,
} from '../models/material.model';
import {
  DEFAULT_PAGE_SIZE,
  MesApiError,
  PAGE_SIZE_OPTIONS,
  SortState,
  buildSorting,
} from '../models/common.model';
import { WarehouseDto } from '../models/basic-data.model';
import { MaterialService } from '../services/material.service';
import { WarehouseService } from '../services/warehouse.service';

/**
 * 物料主数据列表页：分页、排序、筛选、增删改查，错误统一展示后端业务错误码。
 * 仅对接 API规范 §8.1.1 #1–#5 五个端点。
 */
@Component({
  selector: 'app-material-list',
  imports: [CommonModule, FormsModule],
  templateUrl: './material-list.component.html',
})
export class MaterialListComponent implements OnInit {
  private readonly materialService = inject(MaterialService);
  private readonly warehouseService = inject(WarehouseService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly filterInput$ = new Subject<string>();

  readonly categoryOptions = MATERIAL_CATEGORY_OPTIONS;
  readonly sortableFields = MATERIAL_SORTABLE_FIELDS;
  readonly pageSizeOptions = PAGE_SIZE_OPTIONS;

  items: MaterialDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = DEFAULT_PAGE_SIZE;
  filterText = '';
  categoryFilter: MaterialCategory | '' = '';
  isActiveFilter: '' | 'true' | 'false' = '';
  sort: SortState | null = { field: 'creationTime', direction: 'desc' };

  loading = false;
  error: MesApiError | null = null;
  notice: string | null = null;

  formOpen = false;
  formMode: 'create' | 'edit' = 'create';
  editingId: string | null = null;
  form: CreateUpdateMaterialDto = createEmptyMaterial();
  formError: MesApiError | null = null;
  saving = false;

  confirmDeleteId: string | null = null;
  deleting = false;

  warehouseOptions: WarehouseDto[] = [];

  ngOnInit(): void {
    this.filterInput$
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe(value => {
        this.filterText = value;
        this.page = 1;
        this.load();
      });
    this.load();
    this.loadWarehouseOptions();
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
    this.materialService
      .list({
        filter: this.filterText,
        sorting: buildSorting(this.sort),
        page: this.page,
        pageSize: this.pageSize,
        category: this.categoryFilter || null,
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

  loadWarehouseOptions(): void {
    this.warehouseService
      .options(100)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({ next: list => (this.warehouseOptions = list), error: () => (this.warehouseOptions = []) });
  }

  onFilterInput(value: string): void {
    this.filterInput$.next(value ?? '');
  }

  onCategoryChange(value: MaterialCategory | ''): void {
    this.categoryFilter = value;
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
    this.categoryFilter = '';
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
    this.form = createEmptyMaterial();
    this.formError = null;
    this.error = null;
    this.confirmDeleteId = null;
    this.formOpen = true;
    if (!this.warehouseOptions.length) {
      this.loadWarehouseOptions();
    }
  }

  openEdit(item: MaterialDto): void {
    this.formMode = 'edit';
    this.editingId = item.id;
    this.formError = null;
    this.error = null;
    this.notice = null;
    this.confirmDeleteId = null;
    this.form = {
      code: item.code,
      name: item.name,
      spec: item.spec,
      unit: item.unit,
      category: item.category,
      defaultWarehouseId: item.defaultWarehouseId,
      safetyStockQty: item.safetyStockQty,
      isActive: item.isActive,
    };
    this.formOpen = true;

    // 以详情端点回填，确保表单与库中最新数据一致（#2）
    this.materialService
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
            spec: detail.spec,
            unit: detail.unit,
            category: detail.category,
            defaultWarehouseId: detail.defaultWarehouseId,
            safetyStockQty: detail.safetyStockQty,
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
    this.saving = true;
    this.formError = null;

    const payload: CreateUpdateMaterialDto = {
      code: (this.form.code ?? '').trim(),
      name: (this.form.name ?? '').trim(),
      spec: this.form.spec && this.form.spec.trim() ? this.form.spec.trim() : null,
      unit: (this.form.unit ?? '').trim(),
      category: this.form.category ?? null,
      defaultWarehouseId: this.form.defaultWarehouseId || null,
      safetyStockQty: this.form.safetyStockQty === null || this.form.safetyStockQty === undefined ? 0 : Number(this.form.safetyStockQty),
      isActive: this.form.isActive,
    };

    const request$ =
      this.formMode === 'create' || !this.editingId
        ? this.materialService.create(payload)
        : this.materialService.update(this.editingId, payload);

    request$.pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh())).subscribe({
      next: created => {
        this.saving = false;
        this.formOpen = false;
        this.editingId = null;
        this.notice = this.formMode === 'create' ? `已新增物料 ${created.code}` : `已保存物料 ${created.code}`;
        this.load();
      },
      error: (err: MesApiError) => {
        this.saving = false;
        this.formError = err;
      },
    });
  }

  askDelete(item: MaterialDto): void {
    this.confirmDeleteId = item.id;
    this.notice = null;
    this.error = null;
  }

  cancelDelete(): void {
    this.confirmDeleteId = null;
  }

  confirmDelete(item: MaterialDto): void {
    if (this.deleting) {
      return;
    }
    this.deleting = true;
    this.error = null;
    this.materialService
      .delete(item.id)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: () => {
          this.deleting = false;
          this.confirmDeleteId = null;
          this.notice = `已删除物料 ${item.code}`;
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

  errorLabel(err: MesApiError): string {
    return err.code ?? `HTTP ${err.status}`;
  }

  /** 默认仓库列展示：优先显示已加载的仓库编码与名称，其次展示 id 前 8 位 */
  warehouseName(id: string | null): string {
    if (!id) {
      return '—';
    }
    const hit = this.warehouseOptions.find(item => item.id === id);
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
