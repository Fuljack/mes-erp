import { CommonModule } from '@angular/common';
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
import { WarehouseService } from '../../m1/services/warehouse.service';
import {
  WAREHOUSE_LOCATION_SORTABLE_FIELDS,
  WarehouseLocationDto,
} from '../models/inventory.model';
import { WarehouseLocationService } from '../services/warehouse-location.service';

/**
 * 仓库库位页（M4-S5）：GET /api/app/warehouse-locations。
 * D-M4-2 裁定库位仅作仓库下主数据（拣货位与展示层级），本页只读，
 * 库存粒度维持「物料 × 仓库」，台账与流水不补 locationId。
 */
@Component({
  selector: 'app-warehouse-location-list',
  imports: [CommonModule, FormsModule],
  templateUrl: './warehouse-location-list.component.html',
})
export class WarehouseLocationListComponent implements OnInit {
  private readonly locationService = inject(WarehouseLocationService);
  private readonly warehouseService = inject(WarehouseService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly filterInput$ = new Subject<string>();

  readonly sortableFields = WAREHOUSE_LOCATION_SORTABLE_FIELDS;
  readonly pageSizeOptions = PAGE_SIZE_OPTIONS;

  items: WarehouseLocationDto[] = [];
  totalCount = 0;
  page = 1;
  pageSize = DEFAULT_PAGE_SIZE;
  filterText = '';
  warehouseFilter = '';
  activeFilter = '' as '' | 'true' | 'false';
  sort: SortState | null = { field: 'creationTime', direction: 'desc' };

  loading = false;
  error: MesApiError | null = null;
  warehouseOptions: WarehouseDto[] = [];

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
    this.locationService
      .list({
        filter: this.filterText,
        sorting: buildSorting(this.sort),
        page: this.page,
        pageSize: this.pageSize,
        warehouseId: this.warehouseFilter || null,
        isActive: this.activeFilter === '' ? null : this.activeFilter === 'true',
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

  onWarehouseChange(value: string): void {
    this.warehouseFilter = value || '';
    this.page = 1;
    this.load();
  }

  onActiveChange(value: string): void {
    this.activeFilter = (value || '') as '' | 'true' | 'false';
    this.page = 1;
    this.load();
  }

  resetFilters(): void {
    this.filterText = '';
    this.warehouseFilter = '';
    this.activeFilter = '';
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

  warehouseLabel(item: WarehouseLocationDto): string {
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