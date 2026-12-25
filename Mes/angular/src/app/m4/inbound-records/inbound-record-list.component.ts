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
  INBOUND_RECORD_SORTABLE_FIELDS,
  INBOUND_SOURCE_TYPE_OPTIONS,
  InboundRecordDto,
  InboundSourceType,
  formatQty,
  inboundSourceTypeLabel,
} from '../models/inventory.model';
import { InventoryService } from '../services/inventory.service';

/**
 * 入库记录页（M4-S5）：GET /api/app/inbound-records。
 * 记录来源为生产入库 / 盘盈 / 期初 / 调整，数量恒正。
 */
@Component({
  selector: 'app-inbound-record-list',
  imports: [CommonModule, FormsModule],
  templateUrl: './inbound-record-list.component.html',
})
export class InboundRecordListComponent implements OnInit {
  private readonly inventoryService = inject(InventoryService);
  private readonly warehouseService = inject(WarehouseService);
  private readonly activatedRoute = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly filterInput$ = new Subject<string>();

  readonly sortableFields = INBOUND_RECORD_SORTABLE_FIELDS;
  readonly pageSizeOptions = PAGE_SIZE_OPTIONS;
  readonly sourceTypeOptions = INBOUND_SOURCE_TYPE_OPTIONS;
  readonly formatQty = formatQty;

  items: InboundRecordDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = DEFAULT_PAGE_SIZE;
  filterText = '';
  sourceTypeFilter = '' as InboundSourceType | '';
  warehouseFilter = '';
  sourceDocNo = '';
  batchNo = '';
  sort: SortState | null = { field: 'creationTime', direction: 'desc' };

  loading = false;
  error: MesApiError | null = null;
  warehouseOptions: WarehouseDto[] = [];

  ngOnInit(): void {
    // 支持从库存流水按关联单号跳转进来（M4-S7 A5）：?warehouseId=&sourceDocNo=
    const params = this.activatedRoute.snapshot.queryParamMap;
    const initialWarehouse = params.get('warehouseId');
    const initialSourceDocNo = params.get('sourceDocNo');
    if (initialWarehouse) {
      this.warehouseFilter = initialWarehouse;
    }
    if (initialSourceDocNo) {
      this.sourceDocNo = initialSourceDocNo;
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
      .listInboundRecords({
        filter: this.filterText,
        sorting: buildSorting(this.sort),
        page: this.page,
        pageSize: this.pageSize,
        sourceType: (this.sourceTypeFilter || null) as InboundSourceType | null,
        warehouseId: this.warehouseFilter || null,
        sourceDocNo: this.sourceDocNo.trim() || null,
        batchNo: this.batchNo.trim() || null,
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

  onSourceTypeChange(value: string): void {
    this.sourceTypeFilter = (value || '') as InboundSourceType | '';
    this.page = 1;
    this.load();
  }

  onWarehouseChange(value: string): void {
    this.warehouseFilter = value || '';
    this.page = 1;
    this.load();
  }

  onSourceDocNoChange(value: string): void {
    this.sourceDocNo = value || '';
    this.page = 1;
    this.load();
  }

  onBatchNoChange(value: string): void {
    this.batchNo = value || '';
    this.page = 1;
    this.load();
  }

  resetFilters(): void {
    this.filterText = '';
    this.sourceTypeFilter = '';
    this.warehouseFilter = '';
    this.sourceDocNo = '';
    this.batchNo = '';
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

  sourceTypeText(type: InboundSourceType): string {
    return inboundSourceTypeLabel(type);
  }

  materialLabel(item: InboundRecordDto): string {
    const code = item.materialCode ?? '';
    const name = item.materialName ?? '';
    if (code && name) {
      return `${code} · ${name}`;
    }
    return code || name || item.materialId.substring(0, 8);
  }

  warehouseLabel(item: InboundRecordDto): string {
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