import { Routes } from '@angular/router';

/** M1 基础数据管理路由（对应 API规范 §8.1 的 27 个端点） */
export const m1Routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'materials' },
  {
    path: 'materials',
    loadComponent: () =>
      import('./materials/material-list.component').then(m => m.MaterialListComponent),
  },
  {
    path: 'warehouses',
    loadComponent: () =>
      import('./warehouses/warehouse-list.component').then(m => m.WarehouseListComponent),
  },
  {
    path: 'workshops',
    loadComponent: () =>
      import('./workshops/workshop-list.component').then(m => m.WorkshopListComponent),
  },
  {
    path: 'production-lines',
    loadComponent: () =>
      import('./production-lines/production-line-list.component').then(
        m => m.ProductionLineListComponent,
      ),
  },
  {
    path: 'process-routes',
    loadComponent: () =>
      import('./process-routes/process-route-list.component').then(
        m => m.ProcessRouteListComponent,
      ),
  },
];
