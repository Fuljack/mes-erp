import { Routes } from '@angular/router';

/** M3 工单路由（对应 API规范 §8.3 的工单端点与动词子路径） */
export const m3Routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'work-orders' },
  {
    path: 'work-orders',
    loadComponent: () =>
      import('./work-orders/work-order-list.component').then(m => m.WorkOrderListComponent),
  },
  {
    path: 'work-orders/:id',
    loadComponent: () =>
      import('./work-orders/work-order-detail.component').then(m => m.WorkOrderDetailComponent),
  },
];
