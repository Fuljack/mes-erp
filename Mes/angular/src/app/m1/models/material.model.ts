import { PageQuery } from './common.model';

/** 物料类别枚举，与《数据库设计.md》§3.4 MaterialCategory 一致（API规范 §8.1-D16） */
export type MaterialCategory = 'RawMaterial' | 'SemiFinished' | 'FinishedGood';

export const MATERIAL_CATEGORY_OPTIONS: { value: MaterialCategory; label: string }[] = [
  { value: 'RawMaterial', label: '原材料' },
  { value: 'SemiFinished', label: '半成品' },
  { value: 'FinishedGood', label: '成品' },
];

export function materialCategoryLabel(value: MaterialCategory | null | undefined): string {
  if (!value) {
    return '—';
  }
  const hit = MATERIAL_CATEGORY_OPTIONS.find(item => item.value === value);
  return hit ? hit.label : value;
}

/** MaterialDto（API规范 §8.1.2） */
export interface MaterialDto {
  id: string;
  code: string;
  name: string;
  spec: string | null;
  unit: string;
  category: MaterialCategory | null;
  defaultWarehouseId: string | null;
  safetyStockQty: number;
  isActive: boolean;
  concurrencyStamp: string;
  creationTime: string;
}

/** 新增/全量更新请求体（API规范 §8.1.1 #3 / #4） */
export interface CreateUpdateMaterialDto {
  code: string;
  name: string;
  spec: string | null;
  unit: string;
  category: MaterialCategory | null;
  defaultWarehouseId: string | null;
  safetyStockQty: number;
  isActive: boolean;
  /** 乐观锁并发戳：修改时回传详情接口返回的值，旧值提交将返回 409 */
  concurrencyStamp?: string | null;
}

export interface MaterialQuery extends PageQuery {
  category?: MaterialCategory | null;
  isActive?: boolean | null;
}

/** 物料列表页允许的排序字段白名单（API规范 §8.1.1 #1） */
export const MATERIAL_SORTABLE_FIELDS = [
  'code',
  'name',
  'spec',
  'unit',
  'category',
  'safetyStockQty',
  'isActive',
  'creationTime',
];

export function createEmptyMaterial(): CreateUpdateMaterialDto {
  return {
    code: '',
    name: '',
    spec: null,
    unit: '',
    category: null,
    defaultWarehouseId: null,
    safetyStockQty: 0,
    isActive: true,
    concurrencyStamp: null,
  };
}
