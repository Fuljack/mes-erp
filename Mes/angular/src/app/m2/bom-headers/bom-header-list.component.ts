import { CommonModule } from '@angular/common';
import { ChangeDetectorRef, Component, DestroyRef, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, debounceTime, distinctUntilChanged, finalize } from 'rxjs';

import {
  DEFAULT_PAGE_SIZE,
  MesApiError,
  PAGE_SIZE_OPTIONS,
  SortState,
  buildSorting,
} from '../../m1/models/common.model';
import { MaterialDto } from '../../m1/models/material.model';
import { MaterialService } from '../../m1/services/material.service';
import {
  BOM_HEADER_SORTABLE_FIELDS,
  BomHeaderDto,
  CreateUpdateBomHeaderDto,
  DOCUMENT_STATUS_OPTIONS,
  DocumentStatus,
  createEmptyBomHeader,
  fromDateInputValue,
  isEditableStatus,
  statusBadge,
  statusLabel,
  toDateInputValue,
} from '../models/bom.model';
import { BomService } from '../services/bom.service';

type StatusAction = 'submit' | 'approve' | 'reject' | 'cancel';

/**
 * BOM 版本管理页（M2-S5）：BOM 头增删改查 + 状态流转（submit / approve / reject / cancel）。
 * 明细与展开预览在详情页（/m2/bom-headers/:id），明细为聚合内子资源（D19）。
 */
@Component({
  selector: 'app-bom-header-list',
  imports: [CommonModule, FormsModule, RouterLink],
  templateUrl: './bom-header-list.component.html',
})
export class BomHeaderListComponent implements OnInit {
  private readonly bomService = inject(BomService);
  private readonly materialService = inject(MaterialService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly filterInput$ = new Subject<string>();

  readonly sortableFields = BOM_HEADER_SORTABLE_FIELDS;
  readonly pageSizeOptions = PAGE_SIZE_OPTIONS;
  readonly statusOptions = DOCUMENT_STATUS_OPTIONS;

  items: BomHeaderDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = DEFAULT_PAGE_SIZE;
  filterText = '';
  materialFilter = '';
  statusFilter = '' as DocumentStatus | '';
  sort: SortState | null = { field: 'creationTime', direction: 'desc' };

  loading = false;
  error: MesApiError | null = null;
  /** 操作类错误（提交/审批/驳回/作废/删除）：独立存放，避免被随后的列表刷新清空 */
  actionError: MesApiError | null = null;
  notice: string | null = null;

  formOpen = false;
  formMode: 'create' | 'edit' = 'create';
  editingId: string | null = null;
  form: CreateUpdateBomHeaderDto = createEmptyBomHeader();
  formEffectiveDate = '';
  formError: MesApiError | null = null;
  fieldErrors: Record<string, string> = {};
  saving = false;

  confirmDeleteId: string | null = null;
  deleting = false;

  confirmCancelId: string | null = null;
  runningActionId: string | null = null;

  materialOptions: MaterialDto[] = [];

  ngOnInit(): void {
    this.filterInput$
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroyRef))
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
    this.bomService
      .list({
        filter: this.filterText,
        sorting: buildSorting(this.sort),
        page: this.page,
        pageSize: this.pageSize,
        productMaterialId: this.materialFilter || null,
        status: this.statusFilter || null,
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

  onFilterInput(value: string): void {
    this.filterInput$.next(value ?? '');
  }

  onMaterialChange(value: string): void {
    this.materialFilter = value;
    this.page = 1;
    this.load();
  }

  onStatusChange(value: string): void {
    this.statusFilter = (value || '') as DocumentStatus | '';
    this.page = 1;
    this.load();
  }

  resetFilters(): void {
    this.filterText = '';
    this.materialFilter = '';
    this.statusFilter = '';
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
    this.form = createEmptyBomHeader();
    this.formEffectiveDate = '';
    this.formError = null;
    this.fieldErrors = {};
    this.error = null;
    this.notice = null;
    this.confirmDeleteId = null;
    this.confirmCancelId = null;
    this.formOpen = true;
    if (!this.materialOptions.length) {
      this.loadMaterialOptions();
    }
  }

  openEdit(item: BomHeaderDto): void {
    this.formMode = 'edit';
    this.editingId = item.id;
    this.formError = null;
    this.fieldErrors = {};
    this.error = null;
    this.notice = null;
    this.confirmDeleteId = null;
    this.confirmCancelId = null;
    this.form = {
      productMaterialId: item.productMaterialId,
      versionNo: item.versionNo,
      effectiveDate: item.effectiveDate,
    };
    this.formEffectiveDate = toDateInputValue(item.effectiveDate);
    this.formOpen = true;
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
    if (!this.validateForm()) {
      this.formError = null;
      return;
    }
    this.saving = true;
    this.formError = null;

    const payload: CreateUpdateBomHeaderDto = {
      productMaterialId: this.form.productMaterialId,
      versionNo: (this.form.versionNo ?? '').trim(),
      effectiveDate: fromDateInputValue(this.formEffectiveDate),
    };

    const request$ =
      this.formMode === 'create' || !this.editingId
        ? this.bomService.create(payload)
        : this.bomService.update(this.editingId, payload);

    request$.pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh())).subscribe({
      next: saved => {
        this.saving = false;
        this.formOpen = false;
        this.editingId = null;
        this.notice =
          this.formMode === 'create'
            ? `已新增 BOM ${saved.versionNo}（${saved.productMaterialCode ?? ''}）`
            : `已保存 BOM ${saved.versionNo}`;
        this.load();
      },
      error: (err: MesApiError) => {
        this.saving = false;
        this.formError = err;
      },
    });
  }

  askDelete(item: BomHeaderDto): void {
    this.confirmDeleteId = item.id;
    this.confirmCancelId = null;
    this.notice = null;
    this.error = null;
  }

  cancelDelete(): void {
    this.confirmDeleteId = null;
  }

  confirmDelete(item: BomHeaderDto): void {
    if (this.deleting) {
      return;
    }
    this.deleting = true;
    this.error = null;
    this.actionError = null;
    this.bomService
      .delete(item.id)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: () => {
          this.deleting = false;
          this.confirmDeleteId = null;
          this.notice = `已删除 BOM ${item.versionNo}`;
          if (this.items.length === 1 && this.page > 1) {
            this.page -= 1;
          }
          this.load();
        },
        error: (err: MesApiError) => {
          this.deleting = false;
          this.confirmDeleteId = null;
          this.actionError = err;
          this.load();
        },
      });
  }

  askCancel(item: BomHeaderDto): void {
    this.confirmCancelId = item.id;
    this.confirmDeleteId = null;
    this.notice = null;
    this.error = null;
  }

  dismissCancel(): void {
    this.confirmCancelId = null;
  }

  /** 状态流转：submit / approve / reject / cancel */
  runStatusAction(item: BomHeaderDto, action: StatusAction): void {
    if (this.runningActionId) {
      return;
    }
    this.runningActionId = item.id;
    this.actionError = null;
    this.notice = null;
    this.confirmCancelId = null;

    const service = this.bomService;
    const request$ =
      action === 'submit'
        ? service.submit(item.id)
        : action === 'approve'
          ? service.approve(item.id)
          : action === 'reject'
            ? service.reject(item.id)
            : service.cancel(item.id);

    request$.pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh())).subscribe({
      next: updated => {
        this.runningActionId = null;
        this.notice = `BOM ${updated.versionNo} 已${this.actionLabel(action)}，当前状态 ${statusLabel(updated.status)}`;
        this.load();
      },
      error: (err: MesApiError) => {
        this.runningActionId = null;
        this.actionError = err;
        this.load();
      },
    });
  }

  canEdit(item: BomHeaderDto): boolean {
    return isEditableStatus(item.status);
  }

  statusText(status: DocumentStatus): string {
    return statusLabel(status);
  }

  statusClass(status: DocumentStatus): string {
    return statusBadge(status);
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

  private actionLabel(action: StatusAction): string {
    switch (action) {
      case 'submit':
        return '提交审批';
      case 'approve':
        return '审批通过';
      case 'reject':
        return '驳回';
      default:
        return '作废';
    }
  }

  private validateForm(): boolean {
    const errors: Record<string, string> = {};
    if (!this.form.productMaterialId) {
      errors['productMaterialId'] = '请选择父件（产品）物料';
    }
    const versionNo = (this.form.versionNo ?? '').trim();
    if (!versionNo) {
      errors['versionNo'] = '版本号不能为空';
    } else if (versionNo.length > 16) {
      errors['versionNo'] = '版本号最长 16 个字符';
    }
    this.fieldErrors = errors;
    return Object.keys(errors).length === 0;
  }

  setRequiredField(field: 'productMaterialId' | 'versionNo', value: string | null): void {
    if (field === 'productMaterialId') {
      this.form.productMaterialId = value || '';
    } else {
      this.form.versionNo = value ?? '';
    }
    if (this.fieldErrors[field]) {
      const next = { ...this.fieldErrors };
      delete next[field];
      this.fieldErrors = next;
    }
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
