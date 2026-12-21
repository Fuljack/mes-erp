import { PageQuery } from '../../m1/models/common.model';

/**
 * 工单状态（API规范 §8.1 / 数据库设计 §3.1）
 * 合法流转：Created→Released/Cancelled；Released→InProgress/Cancelled；
 * InProgress→Completed；Completed→Closed；Completed/Cancelled 为终态。
 */
export type WorkOrderStatus = 'Created' | 'Released' | 'InProgress' | 'Completed' | 'Closed' | 'Cancelled';

/**
 * 工单领料明细（API规范 §8.3）
 * 明细是工单聚合内子实体，无独立写入口，全部经工单动词端点维护。
 * remainingQty 不落库，由后端按 requiredQty - issuedQty 计算。
 */
export interface WorkOrderMaterialDto {
  id: string;
  workOrderId: string;
  bomLineId: string;
  materialId: string;
  materialCode: string | null;
  materialName: string | null;
  materialUnit: string | null;
  /** 应领数量（展开用量 × 计划产量） */
  requiredQty: number;
  /** 已领数量 */
  issuedQty: number;
  /** 待领数量 */
  remainingQty: number;
}

/** 工单报工记录（D-M3-6：scrapQty 为 defectiveQty 子集，不计入实际产出） */
export interface WorkOrderReportDto {
  id: string;
  workOrderId: string;
  /** 工序 ID，为空表示按工单整体报工 */
  stepId: string | null;
  stepName: string | null;
  actualHours: number;
  qualifiedQty: number;
  defectiveQty: number;
  scrapQty: number;
  reportTime: string;
  reporterId: string | null;
}

/** 工单（列表不返回明细本体，仅返回 materialCount / reportCount） */
export interface WorkOrderDto {
  id: string;
  /** 工单号：WO + yyyyMMdd + 5 位流水，生成后不可变 */
  orderNo: string;
  productMaterialId: string;
  productMaterialCode: string | null;
  productMaterialName: string | null;
  /** 创建时锁定的 BOM 版本 ID（D-M3-3） */
  bomHeaderId: string;
  bomVersionNo: string | null;
  routeId: string | null;
  routeName: string | null;
  plannedQty: number;
  plannedStartDate: string;
  plannedEndDate: string;
  status: WorkOrderStatus;
  assignedLineId: string | null;
  assignedLineName: string | null;
  /** 累计实际工时 */
  actualHours: number;
  /** 累计实际产出（仅合格数累加） */
  actualOutput: number;
  /** 进度百分比，后端保留两位小数，展示层截断到 100 */
  progressPercent: number;
  materialCount: number;
  reportCount: number;
  materials: WorkOrderMaterialDto[];
  reports: WorkOrderReportDto[];
  creationTime: string;
}

/** 创建工单请求体：创建时按产品取生效 BOM 版本并展开生成领料明细 */
export interface CreateWorkOrderDto {
  productMaterialId: string;
  plannedQty: number;
  plannedStartDate: string;
  plannedEndDate: string;
  routeId: string | null;
  assignedLineId: string | null;
  orderNo: string | null;
}

/** 单条领料条目 */
export interface IssueWorkOrderItemDto {
  materialId: string;
  issuedQty: number;
}

/** 领料确认请求体：M3 只累加已领数量，库存扣减归 M4（D-M3-4） */
export interface IssueWorkOrderDto {
  items: IssueWorkOrderItemDto[];
}

/** 报工请求体：stepId 为空表示按工单整体报工 */
export interface ReportWorkOrderDto {
  stepId: string | null;
  actualHours: number;
  qualifiedQty: number;
  defectiveQty: number;
  scrapQty: number;
  reporterId: string | null;
  reportTime: string | null;
}

/** 工单列表查询参数（§4.1 通用参数 + Filter / status / lineId / 计划开始日期区间） */
export interface WorkOrderQuery extends PageQuery {
  status?: WorkOrderStatus | null;
  lineId?: string | null;
  plannedStartDateFrom?: string | null;
  plannedStartDateTo?: string | null;
}

/** 后端 Sort 白名单（WorkOrderAppService.ApplySorting） */
export const WORK_ORDER_SORTABLE_FIELDS = [
  'orderNo',
  'status',
  'plannedQty',
  'plannedStartDate',
  'plannedEndDate',
  'actualHours',
  'actualOutput',
  'creationTime',
];

interface WorkOrderStatusOption {
  value: WorkOrderStatus;
  label: string;
  badge: string;
}

/** 状态展示口径（列表徽标与筛选下拉共用） */
export const WORK_ORDER_STATUS_OPTIONS: WorkOrderStatusOption[] = [
  { value: 'Created', label: '已创建', badge: 'text-bg-secondary' },
  { value: 'Released', label: '已下达', badge: 'text-bg-info' },
  { value: 'InProgress', label: '生产中', badge: 'text-bg-primary' },
  { value: 'Completed', label: '已完工', badge: 'text-bg-success' },
  { value: 'Closed', label: '已归档', badge: 'text-bg-dark' },
  { value: 'Cancelled', label: '已作废', badge: 'text-bg-danger' },
];

export function workOrderStatusLabel(status: WorkOrderStatus): string {
  const hit = WORK_ORDER_STATUS_OPTIONS.find(option => option.value === status);
  return hit ? hit.label : status;
}

export function workOrderStatusBadge(status: WorkOrderStatus): string {
  const hit = WORK_ORDER_STATUS_OPTIONS.find(option => option.value === status);
  return hit ? hit.badge : 'text-bg-light';
}

/** 下达：Created → Released */
export function canRelease(status: WorkOrderStatus): boolean {
  return status === 'Created';
}

/** 作废：Created / Released → Cancelled（Completed 需走完工冲销） */
export function canCancel(status: WorkOrderStatus): boolean {
  return status === 'Created' || status === 'Released';
}

/** 领料：仅 Released / InProgress 可调用，且不触发状态流转 */
export function canIssue(status: WorkOrderStatus): boolean {
  return status === 'Released' || status === 'InProgress';
}

/** 报工：Released / InProgress，首次报工隐式进入 InProgress */
export function canReport(status: WorkOrderStatus): boolean {
  return status === 'Released' || status === 'InProgress';
}

/** 完工：仅 InProgress，前置校验（领料核销 / 95% 产量 / 工序报全）全部在后端 */
export function canComplete(status: WorkOrderStatus): boolean {
  return status === 'InProgress';
}

/** 归档：Completed → Closed（终态） */
export function canClose(status: WorkOrderStatus): boolean {
  return status === 'Completed';
}

/** 终态不可再流转 */
export function isTerminalStatus(status: WorkOrderStatus): boolean {
  return status === 'Closed' || status === 'Cancelled';
}

export function createEmptyWorkOrder(): CreateWorkOrderDto {
  return {
    productMaterialId: '',
    plannedQty: 0,
    plannedStartDate: '',
    plannedEndDate: '',
    routeId: null,
    assignedLineId: null,
    orderNo: null,
  };
}

/** 进度条宽度：后端可能 > 100（多工序重复报工），展示层截断 */
export function clampPercent(value: number | null | undefined): number {
  const percent = Number(value ?? 0);
  if (!Number.isFinite(percent) || percent <= 0) {
    return 0;
  }
  return Math.min(100, Math.round(percent * 100) / 100);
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
