import { PageQuery } from '../../m1/models/common.model';

/** 单据状态（API规范 §8.1 枚举按名称序列化，app_bom_headers.status） */
export type DocumentStatus = 'Draft' | 'PendingApproval' | 'Approved' | 'Completed' | 'Voided';

/** BOM 明细行（API规范 §8.2） */
export interface BomLineDto {
  id: string;
  headerId: string;
  childMaterialId: string;
  childMaterialCode: string | null;
  childMaterialName: string | null;
  childMaterialUnit: string | null;
  /** 单位用量：每 1 个父件消耗多少子件，保留 4 位小数 */
  quantity: number;
  /** 损耗率，0.05 表示 5% */
  lossRate: number;
  /** 层级，1 为直接子件 */
  bomLevel: number;
}

/** BOM 头（API规范 §8.2；列表不加载 lines，详情返回全量） */
export interface BomHeaderDto {
  id: string;
  productMaterialId: string;
  productMaterialCode: string | null;
  productMaterialName: string | null;
  versionNo: string;
  effectiveDate: string | null;
  status: DocumentStatus;
  lineCount: number;
  lines: BomLineDto[];
  creationTime: string;
}

/** 新增 / 修改 BOM 头请求体 */
export interface CreateUpdateBomHeaderDto {
  productMaterialId: string;
  versionNo: string;
  effectiveDate: string | null;
}

/** 新增明细行请求体 */
export interface CreateBomLineDto {
  childMaterialId: string;
  quantity: number;
  lossRate: number;
  bomLevel: number;
}

/** 修改明细行请求体（行内改用量 / 损耗率 / 层级） */
export interface UpdateBomLineDto {
  quantity: number;
  lossRate: number;
  bomLevel: number;
}

/** 展开结果中的单条物料用量（D-M2-4 / D-M2-5） */
export interface BomExpansionItemDto {
  materialId: string;
  materialCode: string | null;
  materialName: string | null;
  unit: string | null;
  /** 该物料在展开树中的最小层级，1 为直接子件 */
  level: number;
  /** 汇总用量，已按损耗率折算，保留 4 位小数 */
  totalUsage: number;
}

/** BOM 多级展开结果（D-M2-7） */
export interface BomExpansionDto {
  rootHeaderId: string;
  rootMaterialId: string;
  rootMaterialCode: string | null;
  rootMaterialName: string | null;
  maxLevel: number;
  /** 是否因达到 maxLevel 被截断 */
  maxLevelReached: boolean;
  /** 实际展开到的最深层级 */
  reachedLevel: number;
  headerCacheHits: number;
  headerCacheMisses: number;
  items: BomExpansionItemDto[];
}

/** 展开请求体 */
export interface ExpandBomHeaderInput {
  maxLevel: number | null;
  includeLossRate: boolean;
}

/** BOM 头列表查询参数（§4.1 通用参数 + Filter / productMaterialId / status） */
export interface BomHeaderQuery extends PageQuery {
  productMaterialId?: string | null;
  status?: DocumentStatus | null;
}

/** 后端 Sort 白名单（BomHeaderAppService.Sort） */
export const BOM_HEADER_SORTABLE_FIELDS = [
  'versionNo',
  'status',
  'effectiveDate',
  'productMaterialId',
  'creationTime',
];

/** 展开层级默认值与硬上限（D-M2-4） */
export const DEFAULT_MAX_LEVEL = 10;
export const MAX_MAX_LEVEL = 20;

interface DocumentStatusOption {
  value: DocumentStatus;
  label: string;
  badge: string;
}

/** 状态展示口径（列表徽标与筛选下拉共用） */
export const DOCUMENT_STATUS_OPTIONS: DocumentStatusOption[] = [
  { value: 'Draft', label: '草稿', badge: 'text-bg-secondary' },
  { value: 'PendingApproval', label: '待审批', badge: 'text-bg-warning' },
  { value: 'Approved', label: '已审批', badge: 'text-bg-success' },
  { value: 'Voided', label: '已作废', badge: 'text-bg-dark' },
];

export function statusLabel(status: DocumentStatus): string {
  const hit = DOCUMENT_STATUS_OPTIONS.find(option => option.value === status);
  return hit ? hit.label : status;
}

export function statusBadge(status: DocumentStatus): string {
  const hit = DOCUMENT_STATUS_OPTIONS.find(option => option.value === status);
  return hit ? hit.badge : 'text-bg-light';
}

/** 仅草稿可编辑明细与头信息（T-BOM-08） */
export function isEditableStatus(status: DocumentStatus): boolean {
  return status === 'Draft';
}

export function createEmptyBomHeader(): CreateUpdateBomHeaderDto {
  return { productMaterialId: '', versionNo: '', effectiveDate: null };
}

export function createEmptyBomLine(): CreateBomLineDto {
  return { childMaterialId: '', quantity: 1, lossRate: 0, bomLevel: 1 };
}

/** 后端 date 列序列化为 ISO 时间串，input[type=date] 需要 yyyy-MM-dd */
export function toDateInputValue(value: string | null): string {
  if (!value) {
    return '';
  }
  return value.length >= 10 ? value.substring(0, 10) : value;
}

/** 提交前把 yyyy-MM-dd 补成后端可解析的日期时间串 */
export function fromDateInputValue(value: string | null): string | null {
  if (!value) {
    return null;
  }
  return value.length === 10 ? `${value}T00:00:00` : value;
}
