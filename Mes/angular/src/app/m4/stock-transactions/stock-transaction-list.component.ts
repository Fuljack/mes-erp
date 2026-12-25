import { CommonModule } from '@angular/common';
import { MesPermissionDirective } from '../../core/mes-permission.directive';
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
import { WarehouseDto } from '../../m1/models/basic-data.model';
import { WarehouseService } from '../../m1/services/warehouse.service';
import {
  STOCK_TRANSACTION_SORTABLE_FIELDS,
  StockTransactionDto,
  TRANSACTION_TYPE_OPTIONS,
  TransactionType,
  formatQty,
  fromDateInputValue,
  toEndDateInputValue,
  transactionTypeBadge,
  transactionTypeLabel,
} from '../models/inventory.model';
import { InventoryService } from '../services/inventory.service';

/**
 * 库存流水页（M4-S5）：GET /api/app/stock-transactions。
 * 流水为只读台账变更记录，Qty 带符号（入库正、出库负、红冲与原流水反向）。
 */
@Component({
  selector: 'app-stock-transaction-list',
  imports: [CommonModule, FormsModule, RouterLink, MesPermissionDirective],
  templateUrl: './stock-transaction-list.component.html',
})
export class StockTransactionListComponent implements OnInit {
  private readonly inventoryService = inject(InventoryService);
  private readonly warehouseService = inject(WarehouseService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly filterInput$ = new Subject<string>();

  readonly sortableFields = STOCK_TRANSACTION_SORTABLE_FIELDS;
  readonly pageSizeOptions = PAGE_SIZE_OPTIONS;
  readonly typeOptions = TRANSACTION_TYPE_OPTIONS;
  readonly formatQty = formatQty;

  items: StockTransactionDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = DEFAULT_PAGE_SIZE;
  filterText = '';
  typeFilter = '' as TransactionType | '';
  warehouseFilter = '';
  referenceDocNo = '';
  dateFrom = '';
  dateTo = '';
  sort: SortState | null = { field: 'createTime', direction: 'desc' };

  loading = false;
  error: MesApiError | null = null;
  warehouseOptions: WarehouseDto[] = [];

  /** 红冲弹窗状态（D-M4-4：红冲追加反向流水，不修改原流水） */
  reverseOpen = false;
  reverseTarget: StockTransactionDto | null = null;
  reverseReason = '';
  reversing = false;
  reverseError: MesApiError | null = null;
  /** 红冲成功后的提示语，含新生成的流水单号 */
  notice: string | null = null;

  ngOnInit(): void {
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
      .listStockTransactions({
        filter: this.filterText,
        sorting: buildSorting(this.sort),
        page: this.page,
        pageSize: this.pageSize,
        type: (this.typeFilter || null) as TransactionType | null,
        warehouseId: this.warehouseFilter || null,
        referenceDocNo: this.referenceDocNo.trim() || null,
        createTimeFrom: fromDateInputValue(this.dateFrom),
        createTimeTo: toEndDateInputValue(this.dateTo),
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

  onTypeChange(value: string): void {
    this.typeFilter = (value || '') as TransactionType | '';
    this.page = 1;
    this.load();
  }

  onWarehouseChange(value: string): void {
    this.warehouseFilter = value || '';
    this.page = 1;
    this.load();
  }

  onReferenceDocNoChange(value: string): void {
    this.referenceDocNo = value || '';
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
    this.typeFilter = '';
    this.warehouseFilter = '';
    this.referenceDocNo = '';
    this.dateFrom = '';
    this.dateTo = '';
    this.sort = { field: 'createTime', direction: 'desc' };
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

  typeText(type: TransactionType): string {
    return transactionTypeLabel(type);
  }

  typeClass(type: TransactionType): string {
    return transactionTypeBadge(type);
  }

  materialLabel(item: StockTransactionDto): string {
    const code = item.materialCode ?? '';
    const name = item.materialName ?? '';
    if (code && name) {
      return `${code} · ${name}`;
    }
    return code || name || item.materialId.substring(0, 8);
  }

  warehouseLabel(item: StockTransactionDto): string {
    return item.warehouseName ?? item.warehouseId.substring(0, 8);
  }

  errorLabel(err: MesApiError): string {
    return err.message || err.code || `HTTP ${err.status}`;
  }

  /** 红冲来源（M4-S7 修复项）：优先显示原流水的关联单号，原流水不在当前页时回退为 ID 前 8 位 */
  originalLabel(item: StockTransactionDto): string {
    if (!item.originalTransactionId) {
      return '—';
    }
    const origin = this.items.find(other => other.id === item.originalTransactionId);
    return origin?.referenceDocNo || item.originalTransactionId.substring(0, 8);
  }

  /**
   * 关联单号跳转（M4-S7 A5）：
   * WO → 工单列表并按单号过滤；SA → 对应出入库记录页按来源/去向单号过滤；
   * IN → 入库记录页并按物料所在仓库过滤（入库记录当前无入库单号字段，见 S7 遗留项）。
   */
  docLink(
    item: StockTransactionDto,
  ): { path: string[]; queryParams: Record<string, string> } | null {
    const docNo = (item.referenceDocNo ?? '').trim();
    if (!docNo) {
      return null;
    }
    if (docNo.startsWith('WO')) {
      return { path: ['/m3/work-orders'], queryParams: { filter: docNo } };
    }
    if (docNo.startsWith('SA')) {
      return item.transactionType === 'Outbound'
        ? { path: ['/m4/outbound-records'], queryParams: { targetDocNo: docNo } }
        : { path: ['/m4/inbound-records'], queryParams: { sourceDocNo: docNo } };
    }
    if (docNo.startsWith('IN')) {
      return { path: ['/m4/inbound-records'], queryParams: { warehouseId: item.warehouseId } };
    }
    return null;
  }

  /** 红冲流水自身不可再红冲；已被红冲过的原流水亦不可重复红冲 */
  canReverse(item: StockTransactionDto): boolean {
    if (item.transactionType === 'Reversal') {
      return false;
    }
    return !this.items.some(
      other => other.transactionType === 'Reversal' && other.originalTransactionId === item.id,
    );
  }

  openReverse(item: StockTransactionDto): void {
    this.reverseTarget = item;
    this.reverseReason = '';
    this.reverseError = null;
    this.reverseOpen = true;
  }

  closeReverse(): void {
    if (this.reversing) {
      return;
    }
    this.reverseOpen = false;
    this.reverseTarget = null;
    this.reverseReason = '';
    this.reverseError = null;
  }

  submitReverse(): void {
    if (this.reversing || !this.reverseTarget) {
      return;
    }
    const target = this.reverseTarget;
    this.reversing = true;
    this.reverseError = null;
    this.inventoryService
      .reverse({
        originalTransactionId: target.id,
        reason: this.reverseReason.trim() || null,
      })
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => {
          this.reversing = false;
          this.refresh();
        }),
      )
      .subscribe({
        next: result => {
          this.reverseOpen = false;
          this.reverseTarget = null;
          this.reverseReason = '';
          this.notice = `红冲成功：已生成红冲流水 ${result.documentNo ?? '—'}，当前在库 ${formatQty(result.onHandQty)}`;
          this.load();
        },
        error: (err: MesApiError) => {
          this.reverseError = err;
        },
      });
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