import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';

import { buildListParams, PagedResult } from '../../m1/models/common.model';
import { MesApiService } from '../../m1/services/mes-api.service';
import {
  CreateWorkOrderDto,
  IssueWorkOrderDto,
  ReportWorkOrderDto,
  WorkOrderDto,
  WorkOrderMaterialDto,
  WorkOrderQuery,
} from '../models/work-order.model';

/**
 * 生产工单接口（API规范 §8.3 / 契约冻结 D-M3-7，2026-12-22）。
 * 路径统一 /api/app/work-orders；动词子路径只承载状态流转，不接受整体实体覆盖式更新。
 * 10 个端点：CRUD 三项 + 领料明细查询 + 6 个流转动词（release / issue / report / complete / close / cancel）。
 */
@Injectable({ providedIn: 'root' })
export class WorkOrderService {
  private readonly api = inject(MesApiService);
  private readonly path = '/api/app/work-orders';

  /** 分页查询：Filter 匹配工单号与产品编码/名称，支持状态、产线、计划开始日期区间 */
  list(query: WorkOrderQuery): Observable<PagedResult<WorkOrderDto>> {
    return this.api.list<WorkOrderDto>(
      this.path,
      buildListParams(query, {
        status: query.status,
        lineId: query.lineId,
        plannedStartDateFrom: query.plannedStartDateFrom,
        plannedStartDateTo: query.plannedStartDateTo,
      }),
    );
  }

  /** 详情：含领料明细与报工记录 */
  get(id: string): Observable<WorkOrderDto> {
    return this.api.get<WorkOrderDto>(`${this.path}/${id}`);
  }

  /** 领料明细，不分页；服务端返回裸数组（List<WorkOrderMaterialDto>） */
  getMaterials(id: string): Observable<WorkOrderMaterialDto[]> {
    return this.api.get<WorkOrderMaterialDto[]>(`${this.path}/${id}/materials`).pipe(map(list => list ?? []));
  }

  /** 创建：服务端取号、锁定生效 BOM 版本并展开生成领料明细，初始状态 Created */
  create(input: CreateWorkOrderDto): Observable<WorkOrderDto> {
    return this.api.create<WorkOrderDto>(this.path, input);
  }

  /** 下达：Created → Released，并复核锁定 BOM 版本仍为 Approved */
  release(id: string): Observable<WorkOrderDto> {
    return this.api.create<WorkOrderDto>(`${this.path}/${id}/release`, {});
  }

  /** 作废：Created / Released → Cancelled */
  cancel(id: string): Observable<WorkOrderDto> {
    return this.api.create<WorkOrderDto>(`${this.path}/${id}/cancel`, {});
  }

  /** 领料确认：按物料累加已领数量，不触发状态流转，库存账务扣减归 M4（D-M3-4） */
  issue(id: string, input: IssueWorkOrderDto): Observable<WorkOrderDto> {
    return this.api.create<WorkOrderDto>(`${this.path}/${id}/issue`, input);
  }

  /** 报工：stepId 有值为按工序报工，为 null 为整体报工；首次报工隐式进入 InProgress */
  report(id: string, input: ReportWorkOrderDto): Observable<WorkOrderDto> {
    return this.api.create<WorkOrderDto>(`${this.path}/${id}/report`, input);
  }

  /** 完工入库：InProgress → Completed，前置校验全部在后端 */
  complete(id: string): Observable<WorkOrderDto> {
    return this.api.create<WorkOrderDto>(`${this.path}/${id}/complete`, {});
  }

  /** 归档：Completed → Closed，终态 */
  close(id: string): Observable<WorkOrderDto> {
    return this.api.create<WorkOrderDto>(`${this.path}/${id}/close`, {});
  }
}
