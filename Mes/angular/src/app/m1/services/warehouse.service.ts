import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';

import {
  CreateUpdateWarehouseDto,
  WarehouseDto,
  WarehouseQuery,
} from '../models/basic-data.model';
import { buildListParams, PagedResult, buildSorting } from '../models/common.model';
import { MesApiService } from './mes-api.service';

/** 仓库维护接口（API规范 §8.1.1 #6–#10） */
@Injectable({ providedIn: 'root' })
export class WarehouseService {
  private readonly api = inject(MesApiService);
  private readonly path = '/api/app/warehouses';

  list(query: WarehouseQuery): Observable<PagedResult<WarehouseDto>> {
    return this.api.list<WarehouseDto>(
      this.path,
      buildListParams(query, { parentId: query.parentId, isActive: query.isActive }),
    );
  }

  /** 上级仓库下拉候选（按编码升序，仅启用仓库，取前 100 条） */
  options(maxResultCount = 100): Observable<WarehouseDto[]> {
    const query: WarehouseQuery = {
      sorting: buildSorting({ field: 'code', direction: 'asc' }),
      page: 1,
      pageSize: maxResultCount,
      isActive: true,
    };
    return this.api
      .list<WarehouseDto>(this.path, buildListParams(query, { isActive: query.isActive }))
      .pipe(map(result => result.items ?? []));
  }

  get(id: string): Observable<WarehouseDto> {
    return this.api.get<WarehouseDto>(`${this.path}/${id}`);
  }

  create(input: CreateUpdateWarehouseDto): Observable<WarehouseDto> {
    return this.api.create<WarehouseDto>(this.path, input);
  }

  update(id: string, input: CreateUpdateWarehouseDto): Observable<WarehouseDto> {
    return this.api.update<WarehouseDto>(`${this.path}/${id}`, input);
  }

  delete(id: string): Observable<void> {
    return this.api.delete(`${this.path}/${id}`);
  }
}
