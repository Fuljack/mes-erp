import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';

import {
  CreateUpdateWorkshopDto,
  WorkshopDto,
} from '../models/basic-data.model';
import { buildListParams, buildSorting, PageQuery, PagedResult } from '../models/common.model';
import { MesApiService } from './mes-api.service';

/** 车间管理接口（API规范 §8.1.1 #11–#15） */
@Injectable({ providedIn: 'root' })
export class WorkshopService {
  private readonly api = inject(MesApiService);
  private readonly path = '/api/app/workshops';

  list(query: PageQuery): Observable<PagedResult<WorkshopDto>> {
    return this.api.list<WorkshopDto>(this.path, buildListParams(query));
  }

  /** 下拉候选（按名称升序，取前 100 条） */
  options(maxResultCount = 100): Observable<WorkshopDto[]> {
    const query: PageQuery = {
      sorting: buildSorting({ field: 'name', direction: 'asc' }),
      page: 1,
      pageSize: maxResultCount,
    };
    return this.api
      .list<WorkshopDto>(this.path, buildListParams(query))
      .pipe(map(result => result.items ?? []));
  }

  get(id: string): Observable<WorkshopDto> {
    return this.api.get<WorkshopDto>(`${this.path}/${id}`);
  }

  create(input: CreateUpdateWorkshopDto): Observable<WorkshopDto> {
    return this.api.create<WorkshopDto>(this.path, input);
  }

  update(id: string, input: CreateUpdateWorkshopDto): Observable<WorkshopDto> {
    return this.api.update<WorkshopDto>(`${this.path}/${id}`, input);
  }

  delete(id: string): Observable<void> {
    return this.api.delete(`${this.path}/${id}`);
  }
}
