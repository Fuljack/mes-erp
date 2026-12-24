import { RoutesService, eLayoutType } from '@abp/ng.core';
import { APP_INITIALIZER } from '@angular/core';

export const APP_ROUTE_PROVIDER = [
  { provide: APP_INITIALIZER, useFactory: configureRoutes, deps: [RoutesService], multi: true },
];

function configureRoutes(routesService: RoutesService) {
  return () => {
    routesService.add([
      {
        path: '/',
        name: '::Menu:Home',
        iconClass: 'fas fa-home',
        order: 1,
        layout: eLayoutType.application,
      },
      {
        path: '/m1',
        name: 'M1 基础数据',
        iconClass: 'fas fa-database',
        order: 2,
        layout: eLayoutType.application,
      },
      {
        path: '/m1/materials',
        name: '物料主数据',
        parentName: 'M1 基础数据',
        order: 1,
        layout: eLayoutType.application,
      },
      {
        path: '/m1/warehouses',
        name: '仓库维护',
        parentName: 'M1 基础数据',
        order: 2,
        layout: eLayoutType.application,
      },
      {
        path: '/m1/workshops',
        name: '车间管理',
        parentName: 'M1 基础数据',
        order: 3,
        layout: eLayoutType.application,
      },
      {
        path: '/m1/production-lines',
        name: '产线管理',
        parentName: 'M1 基础数据',
        order: 4,
        layout: eLayoutType.application,
      },
      {
        path: '/m1/process-routes',
        name: '工艺路线定义',
        parentName: 'M1 基础数据',
        order: 5,
        layout: eLayoutType.application,
      },
      {
        path: '/m2',
        name: 'M2 BOM 管理',
        iconClass: 'fas fa-sitemap',
        order: 3,
        layout: eLayoutType.application,
      },
      {
        path: '/m2/bom-headers',
        name: 'BOM 版本管理',
        parentName: 'M2 BOM 管理',
        order: 1,
        layout: eLayoutType.application,
      },
      {
        path: '/m3',
        name: 'M3 生产工单',
        iconClass: 'fas fa-clipboard-list',
        order: 4,
        layout: eLayoutType.application,
      },
      {
        path: '/m3/work-orders',
        name: '工单管理',
        parentName: 'M3 生产工单',
        order: 1,
        layout: eLayoutType.application,
      },
      {
        path: '/m4',
        name: 'M4 库存管理',
        iconClass: 'fas fa-boxes-stacked',
        order: 5,
        layout: eLayoutType.application,
      },
      {
        path: '/m4/inventories',
        name: '库存台账',
        parentName: 'M4 库存管理',
        order: 1,
        layout: eLayoutType.application,
      },
      {
        path: '/m4/stock-transactions',
        name: '库存流水',
        parentName: 'M4 库存管理',
        order: 2,
        layout: eLayoutType.application,
      },
      {
        path: '/m4/inbound-records',
        name: '入库记录',
        parentName: 'M4 库存管理',
        order: 3,
        layout: eLayoutType.application,
      },
      {
        path: '/m4/outbound-records',
        name: '出库记录',
        parentName: 'M4 库存管理',
        order: 4,
        layout: eLayoutType.application,
      },
      {
        path: '/m4/warehouse-locations',
        name: '仓库库位',
        parentName: 'M4 库存管理',
        order: 5,
        layout: eLayoutType.application,
      },
    ]);
  };
}
