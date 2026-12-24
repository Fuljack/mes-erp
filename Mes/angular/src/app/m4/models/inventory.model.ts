/**
 * M4 库存模型（API规范 §8.4，2026-12-25）。
 * 枚举以字符串形式传递（后端 MesStringEnumConverter 序列化为枚举名）。
 */

/** 流水类型：入库 / 出库 / 红冲 */
export type TransactionType = 'Inbound' | 'Outbound' | 'Reversal';

/** 入库来源类型 */
export type InboundSourceType = 'Production' | 'StocktakeGain' | 'Opening' | 'Adjustment';

/** 出库去向类型 */
export type OutboundTargetType = 'Production' | 'StocktakeLoss' | 'Opening' | 'Adjustment';

/** 库存台账行 */
export interface InventoryDto {
  id: string;
  materialId: string;
  materialCode: string | null;
  materialName: string | null;
  materialUnit: string | null;
  warehouseId: string;
  warehouseName: string | null;
  onHandQty: number;
  reservedQty: number;
  availableQty: number;
  safetyStockQty: number;
  isBelowSafetyStock: boolean;
  lastUpdatedTime: string;
  creationTime: string;
}

/** 库存流水 */
export interface StockTransactionDto {
  id: string;
  transactionType: TransactionType;
  materialId: string;
  materialCode: string | null;
  materialName: string | null;
  materialUnit: string | null;
  warehouseId: string;
  warehouseName: string | null;
  qty: number;
  unitCost: number | null;
  referenceDocNo: string | null;
  originalTransactionId: string | null;
  /** 调整原因 / 红冲原因（回归 4.9：原因在流水中可查看） */
  reason: string | null;
  createTime: string;
}

/** 入库记录 */
export interface InboundRecordDto {
  id: string;
  sourceType: InboundSourceType;
  sourceDocNo: string;
  materialId: string;
  materialCode: string | null;
  materialName: string | null;
  materialUnit: string | null;
  warehouseId: string;
  warehouseName: string | null;
  qty: number;
  batchNo: string | null;
  creationTime: string;
}

/** 出库记录 */
export interface OutboundRecordDto {
  id: string;
  targetType: OutboundTargetType;
  targetDocNo: string;
  materialId: string;
  materialCode: string | null;
  materialName: string | null;
  materialUnit: string | null;
  warehouseId: string;
  warehouseName: string | null;
  qty: number;
  creationTime: string;
}

/** 库位（只读，D-M4-2 / D-M4-20） */
export interface WarehouseLocationDto {
  id: string;
  warehouseId: string;
  warehouseName: string | null;
  code: string;
  name: string | null;
  isActive: boolean;
  creationTime: string;
}

/** 台账查询 */
export interface InventoryQuery {
  filter?: string | null;
  sorting?: string | null;
  page?: number;
  pageSize?: number;
  materialId?: string | null;
  warehouseId?: string | null;
  belowSafetyStock?: boolean | null;
}

/** 流水查询 */
export interface StockTransactionQuery {
  filter?: string | null;
  sorting?: string | null;
  page?: number;
  pageSize?: number;
  type?: TransactionType | null;
  materialId?: string | null;
  warehouseId?: string | null;
  referenceDocNo?: string | null;
  createTimeFrom?: string | null;
  createTimeTo?: string | null;
}

/** 入库记录查询 */
export interface InboundRecordQuery {
  filter?: string | null;
  sorting?: string | null;
  page?: number;
  pageSize?: number;
  sourceType?: InboundSourceType | null;
  materialId?: string | null;
  warehouseId?: string | null;
  sourceDocNo?: string | null;
  batchNo?: string | null;
}

/** 出库记录查询 */
export interface OutboundRecordQuery {
  filter?: string | null;
  sorting?: string | null;
  page?: number;
  pageSize?: number;
  targetType?: OutboundTargetType | null;
  materialId?: string | null;
  warehouseId?: string | null;
  targetDocNo?: string | null;
}

/** 库位查询 */
export interface WarehouseLocationQuery {
  filter?: string | null;
  sorting?: string | null;
  page?: number;
  pageSize?: number;
  warehouseId?: string | null;
  isActive?: boolean | null;
}

/** 盘点调整入参 */
export interface StockAdjustInput {
  materialId: string;
  warehouseId: string;
  countedQty: number;
  reason?: string | null;
}

/** 盘点调整结果：差额为 0 时 isChanged=false、documentNo=null，message 为无差异提示 */
export interface StockAdjustResultDto {
  ledgerId: string;
  materialId: string;
  warehouseId: string;
  onHandQty: number;
  reservedQty: number;
  availableQty: number;
  delta: number;
  isChanged: boolean;
  documentNo: string | null;
  transactionId: string | null;
  message: string | null;
}

/** 红冲入参（POST /api/app/stock-transactions/reversal；单据是否已完成由服务端判定） */
export interface StockReverseInput {
  originalTransactionId: string;
  reason?: string | null;
}

/** 红冲结果：红冲后台账快照 + 新生成的 Reversal 流水 */
export interface StockReverseResultDto {
  ledgerId: string;
  materialId: string;
  warehouseId: string;
  onHandQty: number;
  reservedQty: number;
  availableQty: number;
  delta: number;
  documentNo: string | null;
  transactionId: string | null;
}

/** 台账排序白名单（与后端 ApplySorting 一致） */
export const INVENTORY_SORTABLE_FIELDS = [
  'materialCode',
  'materialName',
  'warehouseId',
  'onHandQty',
  'reservedQty',
  'availableQty',
  'safetyStockQty',
  'lastUpdatedTime',
  'creationTime',
];

/** 流水排序白名单 */
export const STOCK_TRANSACTION_SORTABLE_FIELDS = [
  'materialCode',
  'warehouseId',
  'qty',
  'createTime',
  'transactionType',
];

/** 入库记录排序白名单 */
export const INBOUND_RECORD_SORTABLE_FIELDS = ['materialCode', 'warehouseId', 'qty', 'sourceDocNo', 'creationTime'];

/** 出库记录排序白名单 */
export const OUTBOUND_RECORD_SORTABLE_FIELDS = ['materialCode', 'warehouseId', 'qty', 'targetDocNo', 'creationTime'];

/** 库位排序白名单 */
export const WAREHOUSE_LOCATION_SORTABLE_FIELDS = ['code', 'name', 'warehouseId', 'isActive', 'creationTime'];

/** 流水类型选项 */
export const TRANSACTION_TYPE_OPTIONS: { value: TransactionType; label: string }[] = [
  { value: 'Inbound', label: '入库' },
  { value: 'Outbound', label: '出库' },
  { value: 'Reversal', label: '红冲' },
];

/** 入库来源类型选项 */
export const INBOUND_SOURCE_TYPE_OPTIONS: { value: InboundSourceType; label: string }[] = [
  { value: 'Production', label: '生产入库' },
  { value: 'StocktakeGain', label: '盘盈' },
  { value: 'Opening', label: '期初' },
  { value: 'Adjustment', label: '调整' },
];

/** 出库去向类型选项 */
export const OUTBOUND_TARGET_TYPE_OPTIONS: { value: OutboundTargetType; label: string }[] = [
  { value: 'Production', label: '生产领料' },
  { value: 'StocktakeLoss', label: '盘亏' },
  { value: 'Opening', label: '期初' },
  { value: 'Adjustment', label: '调整' },
];

/** 空盘点调整表单 */
export function createEmptyAdjustForm(): StockAdjustInput {
  return { materialId: '', warehouseId: '', countedQty: 0, reason: '' };
}

export function transactionTypeLabel(type: TransactionType): string {
  const hit = TRANSACTION_TYPE_OPTIONS.find(option => option.value === type);
  return hit ? hit.label : String(type);
}

/** 流水类型徽章：入库绿色、出库橙色、红冲灰色 */
export function transactionTypeBadge(type: TransactionType): string {
  switch (type) {
    case 'Inbound':
      return 'bg-success';
    case 'Outbound':
      return 'bg-warning text-dark';
    case 'Reversal':
      return 'bg-secondary';
    default:
      return 'bg-light text-dark';
  }
}

export function inboundSourceTypeLabel(type: InboundSourceType): string {
  const hit = INBOUND_SOURCE_TYPE_OPTIONS.find(option => option.value === type);
  return hit ? hit.label : String(type);
}

export function outboundTargetTypeLabel(type: OutboundTargetType): string {
  const hit = OUTBOUND_TARGET_TYPE_OPTIONS.find(option => option.value === type);
  return hit ? hit.label : String(type);
}

/** 数量展示：最多 4 位小数，去掉无意义的尾零 */
export function formatQty(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(Number(value))) {
    return '—';
  }
  const fixed = Number(value).toFixed(4);
  return fixed.replace(/\.?0+$/, '');
}

/** 带符号差额展示（盘盈 +、盘亏 -） */
export function formatSignedQty(value: number | null | undefined): string {
  if (value === null || value === undefined || !Number.isFinite(Number(value))) {
    return '—';
  }
  const qty = Number(value);
  return qty > 0 ? `+${formatQty(qty)}` : formatQty(qty);
}

/** date input 值（yyyy-MM-dd）转 ISO 字符串，空值返回 null */
export function fromDateInputValue(value: string): string | null {
  return value ? new Date(`${value}T00:00:00`).toISOString() : null;
}

/** 结束日期取当天 23:59:59，避免区间过滤漏掉当天数据 */
export function toEndDateInputValue(value: string): string | null {
  return value ? new Date(`${value}T23:59:59`).toISOString() : null;
}