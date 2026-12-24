import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

import { buildListParams, buildSorting, PagedResult } from '../../m1/models/common.model';
import {
  InboundRecordDto,
  InboundRecordQuery,
  InventoryDto,
  InventoryQuery,
  OutboundRecordDto,
  OutboundRecordQuery,
  StockAdjustInput,
  StockAdjustResultDto,
  StockReverseInput,
  StockReverseResultDto,
  StockTransactionDto,
  StockTransactionQuery,
} from '../models/inventory.model';
import { MesApiService } from '../../m1/services/mes-api.service';

/**
 * 库存接口（API规范 §8.4，M4-S5）。
 * 台账只读，数量变动只来自工单领料、完工入库与盘点调整。
 */
@Injectable({ providedIn: 'root' })
export class InventoryService {
  private readonly api = inject(MesApiService);
  private readonly inventoryPath = '/api/app/inventories';
  private readonly transactionPath = '/api/app/stock-transactions';
  private readonly inboundPath = '/api/app/inbound-records';
  private readonly outboundPath = '/api/app/outbound-records';

  /** 库存台账分页列表 */
  listInventories(query: InventoryQuery): Observable<PagedResult<InventoryDto>> {
    return this.api.list<InventoryDto>(
      this.inventoryPath,
      buildListParams(query, {
        materialId: query.materialId,
        warehouseId: query.warehouseId,
        belowSafetyStock: query.belowSafetyStock,
      }),
    );
  }

  /** 库存流水分页列表 */
  listStockTransactions(query: StockTransactionQuery): Observable<PagedResult<StockTransactionDto>> {
    return this.api.list<StockTransactionDto>(
      this.transactionPath,
      buildListParams(query, {
        type: query.type,
        materialId: query.materialId,
        warehouseId: query.warehouseId,
        referenceDocNo: query.referenceDocNo,
        createTimeFrom: query.createTimeFrom,
        createTimeTo: query.createTimeTo,
      }),
    );
  }

  /** 入库记录分页列表 */
  listInboundRecords(query: InboundRecordQuery): Observable<PagedResult<InboundRecordDto>> {
    return this.api.list<InboundRecordDto>(
      this.inboundPath,
      buildListParams(query, {
        sourceType: query.sourceType,
        materialId: query.materialId,
        warehouseId: query.warehouseId,
        sourceDocNo: query.sourceDocNo,
        batchNo: query.batchNo,
      }),
    );
  }

  /** 出库记录分页列表 */
  listOutboundRecords(query: OutboundRecordQuery): Observable<PagedResult<OutboundRecordDto>> {
    return this.api.list<OutboundRecordDto>(
      this.outboundPath,
      buildListParams(query, {
        targetType: query.targetType,
        materialId: query.materialId,
        warehouseId: query.warehouseId,
        targetDocNo: query.targetDocNo,
      }),
    );
  }

  /** 盘点调整：差额 0 时后端返回 200 + message（D-M4-18） */
  adjust(input: StockAdjustInput): Observable<StockAdjustResultDto> {
    return this.api.create<StockAdjustResultDto>(`${this.transactionPath}/adjust`, input);
  }

  /** 红冲：生成反向 Reversal 流水，台账回到原流水发生前数值（D-M4-4） */
  reverse(input: StockReverseInput): Observable<StockReverseResultDto> {
    return this.api.create<StockReverseResultDto>(`${this.transactionPath}/reversal`, input);
  }

  /** 台账下拉/排序辅助：按指定字段排序的默认 sorting 串 */
  defaultSorting(field: string, direction: 'asc' | 'desc' = 'desc'): string {
    return buildSorting({ field, direction });
  }
}