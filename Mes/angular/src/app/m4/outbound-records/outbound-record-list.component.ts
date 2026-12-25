import { CommonModule } from '@angular/common';
import { ChangeDetectorRef, Component, DestroyRef, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, debounceTime, distinctUntilChanged, finalize } from 'rxjs';

import {
  DEFAULT_PAGE_SIZE,
  MesApiError,
  PAGE_SIZE_OPTIONS,
  SortState,
  buildSorting,
} from '../../m1/models/common.model';
import { WarehouseDto } from '../../m1/models/basic-data.model';
import { WarehouseService } from '../../m1/services/warehouse.service';
import {
  OUTBOUND_RECORD_SORTABLE_FIELDS,
  OUTBOUND_TARGET_TYPE_OPTIONS,
  OutboundRecordDto,
  OutboundTargetType,
  formatQty,
  outboundTargetTypeLabel,
} from '../models/inventory.model';
import { InventoryService } from '../services/inventory.service';

/**
 * 出库记录页（M4-S5）：GET /api/app/outbound-records。
 * 记录去向为生产领料 / 盘亏 / 期初 / 调整，数量恒正。
 */
@Component({
  selector: 'app-outbound-record-list',
  imports: [CommonModule, FormsModule],
  templateUrl: './outbound-record-list.component.html',
})
export class OutboundRecordListComponent implements OnInit {
  private readonly inventoryService = inject(InventoryService);
  private readonly warehouseService = inject(WarehouseService);
  private readonly activatedRoute = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly filterInput$ = new Subject<string>();

  readonly sortableFields = OUTBOUND_RECORD_SORTABLE_FIELDS;
  readonly pageSizeOptions = PAGE_SIZE_OPTIONS;
  readonly targetTypeOptions = OUTBOUND_TARGET_TYPE_OPTIONS;
  readonly formatQty = formatQty;

  items: OutboundRecordDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = DEFAULT_PAGE_SIZE;
  filterText = '';
  targetTypeFilter = '' as OutboundTargetType | '';
  warehouseFilter = '';
  targetDocNo = '';
  sort: SortState | null = { field: 'creationTime', direction: 'desc' };

  loading = false;
  error: MesApiError | null = null;
  warehouseOptions: WarehouseDto[] = [];

  ngOnInit(): void {
    // 支持从库存流水按关联单号跳转进来（M4-S7 A5）：?warehouseId=&targetDocNo=
    const params = this.activatedRoute.snapshot.queryParamMap;
    const initialWarehouse = params.get('warehouseId');
    const initialTargetDocNo = params.get('targetDocNo');
    if (initialWarehouse) {
      this.warehouseFilter = initialWarehouse;
    }
    if (initialTargetDocNo) {
      this.targetDocNo = initialTargetDocNo;
    }
    this.filterInput$
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed(this.destroyRef))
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
    this.inventoryService
      .listOutboundRecords({
        filter: this.filterText,
        sorting: buildSorting(this.sort),
        page: this.page,
        pageSize: this.pageSize,
        targetType: (this.targetTypeFilter || null) as OutboundTargetType | null,
        warehouseId: this.warehouseFilter || null,
        targetDocNo: this.targetDocNo.trim() || null,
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
      .options(200)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: list => (this.warehouseOptions = list),
        error: () => (this.warehouseOptions = []),
      });
  }

  onFilterInput(value: string): void {
    this.filterInput$.next(value ?? '');
  }

  onTargetTypeChange(value: string): void {
    this.targetTypeFilter = (value || '') as OutboundTargetType | '';
    this.page = 1;
    this.load();
  }

  onWarehouseChange(value: string): void {
    this.warehouseFilter = value || '';
    this.page = 1;
    this.load();
  }

  onTargetDocNoChange(value: string): void {
    this.targetDocNo = value || '';
    this.page = 1;
    this.load();
  }

  resetFilters(): void {
    this.filterText = '';
    this.targetTypeFilter = '';
    this.warehouseFilter = '';
    this.targetDocNo = '';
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

  targetTypeText(type: OutboundTargetType): string {
    return outboundTargetTypeLabel(type);
  }

  materialLabel(item: OutboundRecordDto): string {
    const code = item.materialCode ?? '';
    const name = item.materialName ?? '';
    if (code && name) {
      return `${code} · ${name}`;
    }
    return code || name || item.materialId.substring(0, 8);
  }

  warehouseLabel(item: OutboundRecordDto): string {
    return item.warehouseName ?? item.warehouseId.substring(0, 8);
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