import { Routes } from '@angular/router';

export const appRoutes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    loadChildren: () => import('./home/home.routes').then(m => m.homeRoutes),
  },
  {
    path: 'm1',
    loadChildren: () => import('./m1/m1.routes').then(m => m.m1Routes),
  },
  {
    path: 'm2',
    loadChildren: () => import('./m2/m2.routes').then(m => m.m2Routes),
  },
  {
    path: 'm3',
    loadChildren: () => import('./m3/m3.routes').then(m => m.m3Routes),
  },
  {
    path: 'm4',
    loadChildren: () => import('./m4/m4.routes').then(m => m.m4Routes),
  },
  {
    path: 'account',
    loadChildren: () => import('@abp/ng.account').then(m => m.createRoutes()),
  },
  {
    path: 'identity',
    loadChildren: () => import('@abp/ng.identity').then(m => m.createRoutes()),
  },
  {
    path: 'tenant-management',
    loadChildren: () =>
      import('@abp/ng.tenant-management').then(m => m.createRoutes()),
  },
  {
    path: 'setting-management',
    loadChildren: () =>
      import('@abp/ng.setting-management').then(m => m.createRoutes()),
  },
];
