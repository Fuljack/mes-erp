import { CommonModule } from '@angular/common';
import { MesPermissionDirective } from '../../core/mes-permission.directive';
import { ChangeDetectorRef, Component, DestroyRef, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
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
import { MaterialDto } from '../../m1/models/material.model';
import { MaterialService } from '../../m1/services/material.service';
import { WarehouseService } from '../../m1/services/warehouse.service';
import {
  INVENTORY_SORTABLE_FIELDS,
  InventoryDto,
  StockAdjustInput,
  StockAdjustResultDto,
  createEmptyAdjustForm,
  formatQty,
  formatSignedQty,
} from '../models/inventory.model';
import { InventoryService } from '../services/inventory.service';

/**
 * 库存台账页（M4-S5）：按物料 / 仓库 / 低于安全库存筛选，行内可发起盘点调整。
 * 台账只读，数量由领料、完工入库与盘点调整驱动（IInventoryAppService 注释口径）。
 */
@Component({
  selector: 'app-inventory-list',
  imports: [CommonModule, FormsModule, MesPermissionDirective],
  templateUrl: './inventory-list.component.html',
})
export class InventoryListComponent implements OnInit {
  private readonly inventoryService = inject(InventoryService);
  private readonly materialService = inject(MaterialService);
  private readonly warehouseService = inject(WarehouseService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly filterInput$ = new Subject<string>();

  readonly sortableFields = INVENTORY_SORTABLE_FIELDS;
  readonly pageSizeOptions = PAGE_SIZE_OPTIONS;
  readonly formatQty = formatQty;
  readonly formatSignedQty = formatSignedQty;

  items: InventoryDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = DEFAULT_PAGE_SIZE;
  filterText = '';
  materialFilter = '';
  warehouseFilter = '';
  belowSafetyStockOnly = false;
  sort: SortState | null = { field: 'creationTime', direction: 'desc' };

  loading = false;
  error: MesApiError | null = null;
  actionError: MesApiError | null = null;
  notice: string | null = null;

  materialOptions: MaterialDto[] = [];
  warehouseOptions: WarehouseDto[] = [];

  adjustOpen = false;
  adjustTarget: InventoryDto | null = null;
  adjustForm: StockAdjustInput = createEmptyAdjustForm();
  adjustError: MesApiError | null = null;
  adjustFieldError: string | null = null;
  adjusting = false;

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
      .listInventories({
        filter: this.filterText,
        sorting: buildSorting(this.sort),
        page: this.page,
        pageSize: this.pageSize,
        materialId: this.materialFilter || null,
        warehouseId: this.warehouseFilter || null,
        belowSafetyStock: this.belowSafetyStockOnly ? true : null,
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

  onMaterialChange(value: string): void {
    this.materialFilter = value || '';
    this.page = 1;
    this.load();
  }

  onWarehouseChange(value: string): void {
    this.warehouseFilter = value || '';
    this.page = 1;
    this.load();
  }

  onBelowSafetyStockChange(checked: boolean): void {
    this.belowSafetyStockOnly = checked;
    this.page = 1;
    this.load();
  }

  resetFilters(): void {
    this.filterText = '';
    this.materialFilter = '';
    this.warehouseFilter = '';
    this.belowSafetyStockOnly = false;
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

  openAdjust(item: InventoryDto): void {
    this.adjustTarget = item;
    this.adjustForm = {
      materialId: item.materialId,
      warehouseId: item.warehouseId,
      countedQty: item.onHandQty,
      reason: '',
    };
    this.adjustError = null;
    this.adjustFieldError = null;
    this.notice = null;
    this.error = null;
    this.actionError = null;
    this.adjustOpen = true;
  }

  closeAdjust(): void {
    this.adjustOpen = false;
    this.adjustTarget = null;
    this.adjustError = null;
    this.adjustFieldError = null;
  }

  onCountedQtyChange(value: string | number): void {
    this.adjustForm.countedQty = Number(value);
    this.adjustFieldError = null;
  }

  /** 预览差额 = 实盘 − 在库，供操作者确认盘盈 / 盘亏方向 */
  get adjustDelta(): number {
    const onHand = Number(this.adjustTarget?.onHandQty ?? 0);
    const counted = Number(this.adjustForm.countedQty);
    return Number.isFinite(counted) ? counted - onHand : 0;
  }

  submitAdjust(): void {
    if (this.adjusting || !this.adjustTarget) {
      return;
    }
    const counted = Number(this.adjustForm.countedQty);
    if (!Number.isFinite(counted) || counted < 0) {
      this.adjustFieldError = '实盘数量不能为负';
      return;
    }
    if (!/^\d+(\.\d{1,4})?$/.test(String(counted))) {
      this.adjustFieldError = '实盘数量最多保留 4 位小数';
      return;
    }

    this.adjusting = true;
    this.adjustError = null;
    const reason = (this.adjustForm.reason ?? '').trim();

    this.inventoryService
      .adjust({
        materialId: this.adjustForm.materialId,
        warehouseId: this.adjustForm.warehouseId,
        countedQty: counted,
        reason: reason ? reason : null,
      })
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: (result: StockAdjustResultDto) => {
          this.adjusting = false;
          this.adjustOpen = false;
          this.adjustTarget = null;
          this.notice = result.isChanged
            ? `盘点调整已完成，单号 ${result.documentNo ?? '—'}，差额 ${formatSignedQty(result.delta)}，当前在库 ${formatQty(result.onHandQty)}`
            : result.message ?? '盘点无差异，无需生成调整流水';
          this.load();
        },
        error: (err: MesApiError) => {
          this.adjusting = false;
          this.adjustError = err;
        },
      });
  }

  materialLabel(item: InventoryDto): string {
    const code = item.materialCode ?? '';
    const name = item.materialName ?? '';
    if (code && name) {
      return `${code} · ${name}`;
    }
    return code || name || item.materialId.substring(0, 8);
  }

  warehouseLabel(item: InventoryDto): string {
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