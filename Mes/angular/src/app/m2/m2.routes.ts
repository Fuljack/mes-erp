import { Routes } from '@angular/router';

/** M2 BOM 管理路由（对应 API规范 §8.2 的 BOM 头与明细端点，明细为聚合内子资源 D19） */
export const m2Routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'bom-headers' },
  {
    path: 'bom-headers',
    loadComponent: () =>
      import('./bom-headers/bom-header-list.component').then(m => m.BomHeaderListComponent),
  },
  {
    path: 'bom-headers/:id',
    loadComponent: () =>
      import('./bom-headers/bom-header-detail.component').then(m => m.BomHeaderDetailComponent),
  },
];
