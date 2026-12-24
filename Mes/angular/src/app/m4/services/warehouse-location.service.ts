import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

import { buildListParams, PagedResult } from '../../m1/models/common.model';
import { MesApiService } from '../../m1/services/mes-api.service';
import { WarehouseLocationDto, WarehouseLocationQuery } from '../models/inventory.model';

/**
 * 库位接口（API规范 §8.4，D-M4-20）。
 * 库位为仓库下主数据，接口只读；权限复用 M1 仓库查询权限点（D-M4-10），不新增权限点。
 */
@Injectable({ providedIn: 'root' })
export class WarehouseLocationService {
  private readonly api = inject(MesApiService);
  private readonly path = '/api/app/warehouse-locations';

  list(query: WarehouseLocationQuery): Observable<PagedResult<WarehouseLocationDto>> {
    return this.api.list<WarehouseLocationDto>(
      this.path,
      buildListParams(query, {
        warehouseId: query.warehouseId,
        isActive: query.isActive,
      }),
    );
  }
}