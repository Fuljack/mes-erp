import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';

import { buildListParams, PagedResult } from '../../m1/models/common.model';
import { MesApiService } from '../../m1/services/mes-api.service';
import {
  BomExpansionDto,
  BomHeaderDto,
  BomHeaderQuery,
  BomLineDto,
  CreateBomLineDto,
  CreateUpdateBomHeaderDto,
  ExpandBomHeaderInput,
  UpdateBomLineDto,
} from '../models/bom.model';

/**
 * BOM 头与明细接口（API规范 §8.2）。
 * 明细为聚合内子资源，全部读写走 /api/app/bom-headers/{headerId}/lines（D19），
 * 不存在 /api/app/bom-lines 独立资源路径。
 */
@Injectable({ providedIn: 'root' })
export class BomService {
  private readonly api = inject(MesApiService);
  private readonly path = '/api/app/bom-headers';

  list(query: BomHeaderQuery): Observable<PagedResult<BomHeaderDto>> {
    return this.api.list<BomHeaderDto>(
      this.path,
      buildListParams(query, {
        productMaterialId: query.productMaterialId,
        status: query.status,
      }),
    );
  }

  /** 详情：返回全量明细行（BomHeaderConfiguration 导航 AutoInclude） */
  get(id: string): Observable<BomHeaderDto> {
    return this.api.get<BomHeaderDto>(`${this.path}/${id}`);
  }

  create(input: CreateUpdateBomHeaderDto): Observable<BomHeaderDto> {
    return this.api.create<BomHeaderDto>(this.path, input);
  }

  update(id: string, input: CreateUpdateBomHeaderDto): Observable<BomHeaderDto> {
    return this.api.update<BomHeaderDto>(`${this.path}/${id}`, input);
  }

  /** 删除头：仅 Draft 可删 */
  delete(id: string): Observable<void> {
    return this.api.delete(`${this.path}/${id}`);
  }

  /** 提交审批：Draft → PendingApproval，至少需一条明细 */
  submit(id: string): Observable<BomHeaderDto> {
    return this.api.create<BomHeaderDto>(`${this.path}/${id}/submit`, {});
  }

  /** 审批通过：PendingApproval → Approved */
  approve(id: string): Observable<BomHeaderDto> {
    return this.api.create<BomHeaderDto>(`${this.path}/${id}/approve`, {});
  }

  /** 审批驳回：PendingApproval → Draft（D-M2-2） */
  reject(id: string): Observable<BomHeaderDto> {
    return this.api.create<BomHeaderDto>(`${this.path}/${id}/reject`, {});
  }

  /** 作废：非终态 → Voided */
  cancel(id: string): Observable<BomHeaderDto> {
    return this.api.create<BomHeaderDto>(`${this.path}/${id}/cancel`, {});
  }

  /** 多级展开（按头 id 展开不校验生效状态，D-M2-6） */
  expand(id: string, input: ExpandBomHeaderInput): Observable<BomExpansionDto> {
    return this.api.create<BomExpansionDto>(`${this.path}/${id}/expand`, input);
  }

  /** 明细列表：服务端返回裸数组（List<BomLineDto>），不是 { items } 包装 */
  getLines(headerId: string): Observable<BomLineDto[]> {
    return this.api
      .get<BomLineDto[]>(`${this.path}/${headerId}/lines`)
      .pipe(map(list => list ?? []));
  }

  createLine(headerId: string, input: CreateBomLineDto): Observable<BomLineDto> {
    return this.api.create<BomLineDto>(`${this.path}/${headerId}/lines`, input);
  }

  /** 批量新增：整体成功或整体回滚 */
  createLinesBatch(headerId: string, items: CreateBomLineDto[]): Observable<BomLineDto[]> {
    return this.api.create<BomLineDto[]>(`${this.path}/${headerId}/lines/batch`, { items });
  }

  updateLine(headerId: string, lineId: string, input: UpdateBomLineDto): Observable<BomLineDto> {
    return this.api.update<BomLineDto>(`${this.path}/${headerId}/lines/${lineId}`, input);
  }

  deleteLine(headerId: string, lineId: string): Observable<void> {
    return this.api.delete(`${this.path}/${headerId}/lines/${lineId}`);
  }
}
