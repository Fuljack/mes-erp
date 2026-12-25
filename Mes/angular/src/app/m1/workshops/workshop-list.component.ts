import { CommonModule } from '@angular/common';
import { MesPermissionDirective } from '../../core/mes-permission.directive';
import { Component, DestroyRef, OnInit, inject, ChangeDetectorRef } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, debounceTime, distinctUntilChanged, finalize } from 'rxjs';

import {
  WORKSHOP_SORTABLE_FIELDS,
  CreateUpdateWorkshopDto,
  WorkshopDto,
  createEmptyWorkshop,
} from '../models/basic-data.model';
import {
  DEFAULT_PAGE_SIZE,
  MesApiError,
  PAGE_SIZE_OPTIONS,
  SortState,
  buildSorting,
} from '../models/common.model';
import { WorkshopService } from '../services/workshop.service';

/** 车间管理页：分页、排序、筛选、增删改查（API规范 §8.1.1 #11–#15） */
@Component({
  selector: 'app-workshop-list',
  imports: [CommonModule, FormsModule, MesPermissionDirective],
  templateUrl: './workshop-list.component.html',
})
export class WorkshopListComponent implements OnInit {
  private readonly workshopService = inject(WorkshopService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly filterInput$ = new Subject<string>();

  readonly sortableFields = WORKSHOP_SORTABLE_FIELDS;
  readonly pageSizeOptions = PAGE_SIZE_OPTIONS;

  items: WorkshopDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = DEFAULT_PAGE_SIZE;
  filterText = '';
  sort: SortState | null = { field: 'creationTime', direction: 'desc' };

  loading = false;
  error: MesApiError | null = null;
  notice: string | null = null;

  formOpen = false;
  formMode: 'create' | 'edit' = 'create';
  editingId: string | null = null;
  form: CreateUpdateWorkshopDto = createEmptyWorkshop();
  formError: MesApiError | null = null;
  fieldErrors: Record<string, string> = {};
  saving = false;

  confirmDeleteId: string | null = null;
  deleting = false;

  ngOnInit(): void {
    this.filterInput$
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe(value => {
        this.filterText = value;
        this.page = 1;
        this.load();
      });
    this.load();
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
    this.workshopService
      .list({
        filter: this.filterText,
        sorting: buildSorting(this.sort),
        page: this.page,
        pageSize: this.pageSize,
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

  onFilterInput(value: string): void {
    this.filterInput$.next(value ?? '');
  }

  resetFilters(): void {
    this.filterText = '';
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
    this.form = createEmptyWorkshop();
    this.formError = null;
    this.fieldErrors = {};
    this.error = null;
    this.notice = null;
    this.confirmDeleteId = null;
    this.formOpen = true;
  }

  openEdit(item: WorkshopDto): void {
    this.formMode = 'edit';
    this.editingId = item.id;
    this.formError = null;
    this.fieldErrors = {};
    this.error = null;
    this.notice = null;
    this.confirmDeleteId = null;
    this.form = { name: item.name, location: item.location };
    this.formOpen = true;

    this.workshopService
      .get(item.id)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: detail => {
          if (this.editingId !== detail.id) {
            return;
          }
          this.form = { name: detail.name, location: detail.location };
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

    const payload: CreateUpdateWorkshopDto = {
      name: (this.form.name ?? '').trim(),
      location: this.form.location && this.form.location.trim() ? this.form.location.trim() : null,
    };

    const request$ =
      this.formMode === 'create' || !this.editingId
        ? this.workshopService.create(payload)
        : this.workshopService.update(this.editingId, payload);

    request$.pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh())).subscribe({
      next: saved => {
        this.saving = false;
        this.formOpen = false;
        this.editingId = null;
        this.notice = this.formMode === 'create' ? `已新增车间 ${saved.name}` : `已保存车间 ${saved.name}`;
        this.load();
      },
      error: (err: MesApiError) => {
        this.saving = false;
        this.formError = err;
      },
    });
  }

  askDelete(item: WorkshopDto): void {
    this.confirmDeleteId = item.id;
    this.notice = null;
    this.error = null;
  }

  cancelDelete(): void {
    this.confirmDeleteId = null;
  }

  confirmDelete(item: WorkshopDto): void {
    if (this.deleting) {
      return;
    }
    this.deleting = true;
    this.error = null;
    this.workshopService
      .delete(item.id)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: () => {
          this.deleting = false;
          this.confirmDeleteId = null;
          this.notice = `已删除车间 ${item.name}`;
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

  /** 必填字段变更：写入表单并清除该字段的校验提示 */
  setRequiredField(field: 'name', value: string): void {
    this.form[field] = value;
    if (this.fieldErrors[field]) {
      const next = { ...this.fieldErrors };
      delete next[field];
      this.fieldErrors = next;
    }
  }

  private validateForm(): boolean {
    const errors: Record<string, string> = {};
    if (!(this.form.name ?? '').trim()) {
      errors['name'] = '车间名称不能为空';
    }
    this.fieldErrors = errors;
    return Object.keys(errors).length === 0;
  }

  errorLabel(err: MesApiError): string {
    return err.message || err.code || `HTTP ${err.status}`;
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
