import { PageQuery } from './common.model';

/* ========================= 仓库 Warehouse（API规范 §8.1.1 #6–#10） ========================= */

export interface WarehouseDto {
  id: string;
  code: string;
  name: string;
  parentId: string | null;
  location: string | null;
  isActive: boolean;
  creationTime: string;
}

export interface CreateUpdateWarehouseDto {
  code: string;
  name: string;
  parentId: string | null;
  location: string | null;
  isActive: boolean;
}

export interface WarehouseQuery extends PageQuery {
  parentId?: string | null;
  isActive?: boolean | null;
}

export const WAREHOUSE_SORTABLE_FIELDS = ['code', 'name', 'location', 'isActive', 'creationTime'];

export function createEmptyWarehouse(): CreateUpdateWarehouseDto {
  return { code: '', name: '', parentId: null, location: null, isActive: true };
}

/* ========================= 车间 Workshop（API规范 §8.1.1 #11–#15） ========================= */

export interface WorkshopDto {
  id: string;
  name: string;
  location: string | null;
  creationTime: string;
}

export interface CreateUpdateWorkshopDto {
  name: string;
  location: string | null;
}

export const WORKSHOP_SORTABLE_FIELDS = ['name', 'location', 'creationTime'];

export function createEmptyWorkshop(): CreateUpdateWorkshopDto {
  return { name: '', location: null };
}

/* ========================= 产线 ProductionLine（API规范 §8.1.1 #16–#20） ========================= */

export interface ProductionLineDto {
  id: string;
  name: string;
  workshopId: string;
  creationTime: string;
}

export interface CreateUpdateProductionLineDto {
  name: string;
  workshopId: string | null;
}

export interface ProductionLineQuery extends PageQuery {
  workshopId?: string | null;
}

export const PRODUCTION_LINE_SORTABLE_FIELDS = ['name', 'workshopId', 'creationTime'];

export function createEmptyProductionLine(): CreateUpdateProductionLineDto {
  return { name: '', workshopId: null };
}

/* ========================= 工艺路线 ProcessRoute（API规范 §8.1.1 #21–#27） ========================= */

export interface ProcessRouteDto {
  id: string;
  productMaterialId: string;
  name: string;
  description: string | null;
  creationTime: string;
}

export interface CreateUpdateProcessRouteDto {
  productMaterialId: string | null;
  name: string;
  description: string | null;
}

export interface ProcessRouteQuery extends PageQuery {
  productMaterialId?: string | null;
}

export const PROCESS_ROUTE_SORTABLE_FIELDS = ['name', 'productMaterialId', 'creationTime'];

export function createEmptyProcessRoute(): CreateUpdateProcessRouteDto {
  return { productMaterialId: null, name: '', description: null };
}

/** ProcessStepDto：工序为工艺路线聚合内子实体，仅能经路线路径读写（D13/D3） */
export interface ProcessStepDto {
  id: string;
  routeId: string;
  sequenceNo: number;
  stepName: string;
  standardHours: number | null;
}

/** 新增工序请求体：sequenceNo 未传时由服务端取当前最大序号 +1（D15） */
export interface CreateProcessStepDto {
  sequenceNo: number | null;
  stepName: string;
  standardHours: number | null;
}

export function createEmptyProcessStep(): CreateProcessStepDto {
  return { sequenceNo: null, stepName: '', standardHours: null };
}
