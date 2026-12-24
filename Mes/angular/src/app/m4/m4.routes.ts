import { Routes } from '@angular/router';

/** M4 库存路由（对应 API规范 §8.4 的库存端点） */
export const m4Routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'inventories' },
  {
    path: 'inventories',
    loadComponent: () =>
      import('./inventories/inventory-list.component').then(m => m.InventoryListComponent),
  },
  {
    path: 'stock-transactions',
    loadComponent: () =>
      import('./stock-transactions/stock-transaction-list.component').then(
        m => m.StockTransactionListComponent
      ),
  },
  {
    path: 'inbound-records',
    loadComponent: () =>
      import('./inbound-records/inbound-record-list.component').then(
        m => m.InboundRecordListComponent
      ),
  },
  {
    path: 'outbound-records',
    loadComponent: () =>
      import('./outbound-records/outbound-record-list.component').then(
        m => m.OutboundRecordListComponent
      ),
  },
  {
    path: 'warehouse-locations',
    loadComponent: () =>
      import('./warehouse-locations/warehouse-location-list.component').then(
        m => m.WarehouseLocationListComponent
      ),
  },
];