/** 统一响应包装中的错误项（API规范 §5.1） */
export interface MesErrorItem {
  code: string | null;
  message: string;
  details?: unknown;
}

/** 统一响应包装体（API规范 §2.1） */
export interface MesEnvelope<T> {
  success: boolean;
  data: T | null;
  errors: MesErrorItem[];
}

/** 分页响应 data（API规范 §2.2） */
export interface PagedResult<T> {
  page: number;
  pageSize: number;
  totalCount: number;
  items: T[];
}

/** 不分页列表响应 data（API规范 §8.1.1 #26） */
export interface ListResult<T> {
  items: T[];
}

/** 前端统一的接口错误模型 */
export interface MesApiError {
  status: number;
  code: string | null;
  message: string;
  details?: unknown;
}

export type SortDirection = 'asc' | 'desc';

/** 列表排序状态，序列化为 Sorting=field asc */
export interface SortState {
  field: string;
  direction: SortDirection;
}

/** 通用分页查询参数 */
export interface PageQuery {
  filter?: string | null;
  sorting?: string | null;
  page?: number;
  pageSize?: number;
}

export const DEFAULT_PAGE_SIZE = 10;

export const PAGE_SIZE_OPTIONS = [10, 20, 50];

/** 构造 ABP 列表查询参数（Filter / Sorting / SkipCount / MaxResultCount，API规范 §4.1） */
export function buildListParams(
  query: PageQuery,
  extra: Record<string, unknown> = {},
): Record<string, string | number | boolean> {
  const page = query.page && query.page > 0 ? query.page : 1;
  const pageSize = query.pageSize && query.pageSize > 0 ? query.pageSize : DEFAULT_PAGE_SIZE;
  const params: Record<string, string | number | boolean> = {
    SkipCount: (page - 1) * pageSize,
    MaxResultCount: pageSize,
  };

  if (query.filter && query.filter.trim()) {
    params['Filter'] = query.filter.trim();
  }
  if (query.sorting && query.sorting.trim()) {
    params['Sorting'] = query.sorting.trim();
  }

  Object.keys(extra).forEach(key => {
    const value = extra[key];
    if (value === null || value === undefined || value === '') {
      return;
    }
    params[key] = value as string | number | boolean;
  });

  return params;
}

/** 序列化排序状态为后端 Sorting 表达式 */
export function buildSorting(sort: SortState | null): string | null {
  return sort ? `${sort.field} ${sort.direction}` : null;
}

/** 判断错误是否由业务错误码引起（用于前端分支处理） */
export function hasErrorCode(error: unknown, code: string): boolean {
  return !!error && typeof error === 'object' && (error as MesApiError).code === code;
}
