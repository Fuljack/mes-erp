import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';

import { buildListParams, buildSorting, PagedResult } from '../models/common.model';
import {
  CreateUpdateMaterialDto,
  MaterialDto,
  MaterialQuery,
} from '../models/material.model';
import { MesApiService } from './mes-api.service';

/** 物料主数据接口（API规范 §8.1.1 #1–#5） */
@Injectable({ providedIn: 'root' })
export class MaterialService {
  private readonly api = inject(MesApiService);
  private readonly path = '/api/app/materials';

  list(query: MaterialQuery): Observable<PagedResult<MaterialDto>> {
    return this.api.list<MaterialDto>(
      this.path,
      buildListParams(query, {
        category: query.category,
        isActive: query.isActive,
      }),
    );
  }

  /** 下拉选择用的简化列表（按编码升序，仅启用物料，取前 100 条） */
  options(filter: string | null = null, maxResultCount = 100): Observable<MaterialDto[]> {
    const query: MaterialQuery = {
      filter,
      sorting: buildSorting({ field: 'code', direction: 'asc' }),
      page: 1,
      pageSize: maxResultCount,
      isActive: true,
    };
    return this.api
      .list<MaterialDto>(this.path, buildListParams(query, { isActive: query.isActive }))
      .pipe(map(result => result.items ?? []));
  }

  get(id: string): Observable<MaterialDto> {
    return this.api.get<MaterialDto>(`${this.path}/${id}`);
  }

  create(input: CreateUpdateMaterialDto): Observable<MaterialDto> {
    return this.api.create<MaterialDto>(this.path, input);
  }

  update(id: string, input: CreateUpdateMaterialDto): Observable<MaterialDto> {
    return this.api.update<MaterialDto>(`${this.path}/${id}`, input);
  }

  delete(id: string): Observable<void> {
    return this.api.delete(`${this.path}/${id}`);
  }
}
