import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

import {
  CreateUpdateProductionLineDto,
  ProductionLineDto,
  ProductionLineQuery,
} from '../models/basic-data.model';
import { buildListParams, PagedResult } from '../models/common.model';
import { MesApiService } from './mes-api.service';

/** 产线管理接口（API规范 §8.1.1 #16–#20） */
@Injectable({ providedIn: 'root' })
export class ProductionLineService {
  private readonly api = inject(MesApiService);
  private readonly path = '/api/app/production-lines';

  list(query: ProductionLineQuery): Observable<PagedResult<ProductionLineDto>> {
    return this.api.list<ProductionLineDto>(
      this.path,
      buildListParams(query, { workshopId: query.workshopId }),
    );
  }

  get(id: string): Observable<ProductionLineDto> {
    return this.api.get<ProductionLineDto>(`${this.path}/${id}`);
  }

  create(input: CreateUpdateProductionLineDto): Observable<ProductionLineDto> {
    return this.api.create<ProductionLineDto>(this.path, input);
  }

  update(id: string, input: CreateUpdateProductionLineDto): Observable<ProductionLineDto> {
    return this.api.update<ProductionLineDto>(`${this.path}/${id}`, input);
  }

  delete(id: string): Observable<void> {
    return this.api.delete(`${this.path}/${id}`);
  }
}
