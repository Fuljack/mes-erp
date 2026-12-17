import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

import {
  CreateProcessStepDto,
  CreateUpdateProcessRouteDto,
  ProcessRouteDto,
  ProcessRouteQuery,
  ProcessStepDto,
} from '../models/basic-data.model';
import { buildListParams, PagedResult } from '../models/common.model';
import { MesApiService } from './mes-api.service';

/**
 * 工艺路线与工序接口（API规范 §8.1.1 #21–#27）。
 * 工序为路线聚合内子实体，读写统一走 /api/app/process-routes/{id}/steps（D13/D3）：
 * 冻结契约仅提供「查询工序」与「追加工序」两个端点，不提供工序更新/删除端点。
 */
@Injectable({ providedIn: 'root' })
export class ProcessRouteService {
  private readonly api = inject(MesApiService);
  private readonly path = '/api/app/process-routes';

  list(query: ProcessRouteQuery): Observable<PagedResult<ProcessRouteDto>> {
    return this.api.list<ProcessRouteDto>(
      this.path,
      buildListParams(query, { productMaterialId: query.productMaterialId }),
    );
  }

  get(id: string): Observable<ProcessRouteDto> {
    return this.api.get<ProcessRouteDto>(`${this.path}/${id}`);
  }

  create(input: CreateUpdateProcessRouteDto): Observable<ProcessRouteDto> {
    return this.api.create<ProcessRouteDto>(this.path, input);
  }

  update(id: string, input: CreateUpdateProcessRouteDto): Observable<ProcessRouteDto> {
    return this.api.update<ProcessRouteDto>(`${this.path}/${id}`, input);
  }

  delete(id: string): Observable<void> {
    return this.api.delete(`${this.path}/${id}`);
  }

  /** 工序列表（不分页，按 sequenceNo 升序） */
  getSteps(routeId: string): Observable<ProcessStepDto[]> {
    return this.api.listAll<ProcessStepDto>(`${this.path}/${routeId}/steps`);
  }

  /** 追加工序：sequenceNo 为 null 时由服务端取当前最大序号 +1（D15） */
  createStep(routeId: string, input: CreateProcessStepDto): Observable<ProcessStepDto> {
    return this.api.create<ProcessStepDto>(`${this.path}/${routeId}/steps`, input);
  }
}
