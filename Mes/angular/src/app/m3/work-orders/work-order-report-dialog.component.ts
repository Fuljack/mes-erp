import { CommonModule } from '@angular/common';
import { Component, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { MesApiError } from '../../m1/models/common.model';
import { ProcessStepDto } from '../../m1/models/basic-data.model';
import { ReportWorkOrderDto, WorkOrderDto } from '../models/work-order.model';

/**
 * 报工弹窗（M3-S5）：选工序 + 填产量与工时。
 * 只负责表单收集与前端镜像校验（非负、报废数不超不良数，见 WorkOrder.Report），
 * HTTP 提交与结果处理由父组件完成，弹窗通过 submitted 事件回传请求体。
 */
@Component({
  selector: 'app-work-order-report-dialog',
  imports: [CommonModule, FormsModule],
  templateUrl: './work-order-report-dialog.component.html',
})
export class WorkOrderReportDialogComponent {
  readonly order = input.required<WorkOrderDto>();
  readonly steps = input<ProcessStepDto[]>([]);
  readonly saving = input(false);
  readonly submitError = input<MesApiError | null>(null);
  readonly submitted = output<ReportWorkOrderDto>();
  readonly dismissed = output<void>();

  stepId = '';
  actualHours: number | null = null;
  qualifiedQty: number | null = null;
  defectiveQty: number | null = null;
  scrapQty: number | null = null;
  fieldErrors: Record<string, string> = {};

  /** 已报工工序集合：用于在工序下拉中提示重复报工（后端按累计值处理，不拦截） */
  reportedStepIds(): string[] {
    return (this.order().reports ?? [])
      .map(report => report.stepId)
      .filter((id): id is string => !!id);
  }

  stepHint(stepId: string): string {
    return this.reportedStepIds().indexOf(stepId) >= 0 ? '（已报工，本次为累计）' : '';
  }

  close(): void {
    if (this.saving()) {
      return;
    }
    this.dismissed.emit();
  }

  submit(): void {
    if (this.saving()) {
      return;
    }
    if (!this.validate()) {
      return;
    }

    this.submitted.emit({
      stepId: this.stepId ? this.stepId : null,
      actualHours: Number(this.actualHours ?? 0),
      qualifiedQty: Number(this.qualifiedQty ?? 0),
      defectiveQty: Number(this.defectiveQty ?? 0),
      scrapQty: Number(this.scrapQty ?? 0),
      reporterId: null,
      reportTime: null,
    });
  }

  errorLabel(err: MesApiError): string {
    return err.message || err.code || `HTTP ${err.status}`;
  }

  private validate(): boolean {
    const errors: Record<string, string> = {};
    const hours = Number(this.actualHours ?? 0);
    const qualified = Number(this.qualifiedQty ?? 0);
    const defective = Number(this.defectiveQty ?? 0);
    const scrap = Number(this.scrapQty ?? 0);

    if (!Number.isFinite(hours) || hours < 0) {
      errors['actualHours'] = '实际工时不得为负数';
    }
    if (!Number.isFinite(qualified) || qualified < 0) {
      errors['qualifiedQty'] = '合格数量不得为负数';
    }
    if (!Number.isFinite(defective) || defective < 0) {
      errors['defectiveQty'] = '不良数量不得为负数';
    }
    if (!Number.isFinite(scrap) || scrap < 0) {
      errors['scrapQty'] = '报废数量不得为负数';
    }
    if (!errors['scrapQty'] && !errors['defectiveQty'] && scrap > defective) {
      errors['scrapQty'] = '报废数量不得大于不良数量';
    }

    this.fieldErrors = errors;
    return Object.keys(errors).length === 0;
  }
}
