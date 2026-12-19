import { CommonModule } from '@angular/common';
import { ChangeDetectorRef, Component, DestroyRef, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { finalize } from 'rxjs';

import { MesApiError } from '../../m1/models/common.model';
import { MaterialDto } from '../../m1/models/material.model';
import { MaterialService } from '../../m1/services/material.service';
import {
  BomExpansionDto,
  BomExpansionItemDto,
  BomHeaderDto,
  BomLineDto,
  CreateBomLineDto,
  DEFAULT_MAX_LEVEL,
  ExpandBomHeaderInput,
  MAX_MAX_LEVEL,
  UpdateBomLineDto,
  createEmptyBomLine,
  isEditableStatus,
  statusBadge,
  statusLabel,
} from '../models/bom.model';
import { BomService } from '../services/bom.service';

/**
 * BOM 明细与展开预览页（M2-S5）。
 * 明细读写全部走 /api/app/bom-headers/{headerId}/lines（D19，无 /api/app/bom-lines）；
 * 展开预览调用 POST /api/app/bom-headers/{id}/expand，按物料聚合展示层级与汇总用量。
 */
@Component({
  selector: 'app-bom-header-detail',
  imports: [CommonModule, FormsModule, RouterLink],
  templateUrl: './bom-header-detail.component.html',
})
export class BomHeaderDetailComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly bomService = inject(BomService);
  private readonly materialService = inject(MaterialService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);

  readonly maxLevelLimit = MAX_MAX_LEVEL;
  readonly defaultMaxLevel = DEFAULT_MAX_LEVEL;

  headerId = '';
  header: BomHeaderDto | null = null;
  headerLoading = false;
  error: MesApiError | null = null;
  notice: string | null = null;

  lines: BomLineDto[] = [];
  linesLoading = false;
  linesError: MesApiError | null = null;

  materialOptions: MaterialDto[] = [];

  lineFormOpen = false;
  lineForm: CreateBomLineDto = createEmptyBomLine();
  lineFormError: MesApiError | null = null;
  lineFieldErrors: Record<string, string> = {};
  lineSaving = false;

  batchOpen = false;
  batchText = '';
  batchError: MesApiError | null = null;
  batchSaving = false;

  editingLineId: string | null = null;
  editLine: UpdateBomLineDto = { quantity: 1, lossRate: 0, bomLevel: 1 };
  editError: MesApiError | null = null;
  updatingLineId: string | null = null;

  confirmLineDeleteId: string | null = null;
  deletingLineId: string | null = null;

  expandMaxLevel: number | null = DEFAULT_MAX_LEVEL;
  expandIncludeLossRate = true;
  expanding = false;
  expandError: MesApiError | null = null;
  expansion: BomExpansionDto | null = null;
  /** 已折叠的层级：折叠后隐藏比该层级更深的所有行 */
  collapsedLevels: number[] = [];
  /** 复制展开结果后的提示文案 */
  copyNotice: string | null = null;

  ngOnInit(): void {
    this.headerId = this.route.snapshot.paramMap.get('id') ?? '';
    this.loadHeader();
    this.loadLines();
    this.loadMaterialOptions();
  }

  get editable(): boolean {
    return !!this.header && isEditableStatus(this.header.status);
  }

  get expansionRows(): BomExpansionItemDto[] {
    if (!this.expansion) {
      return [];
    }
    return [...(this.expansion.items ?? [])].sort(
      (a, b) => a.level - b.level || (a.materialCode ?? '').localeCompare(b.materialCode ?? ''),
    );
  }

  /** 展开结果中实际出现的层级（升序） */
  get expansionLevels(): number[] {
    const levels = new Set<number>();
    this.expansionRows.forEach(row => levels.add(row.level));
    return [...levels].sort((a, b) => a - b);
  }

  /** 折叠后可见行：隐藏比最浅折叠层级更深的所有行 */
  get visibleRows(): BomExpansionItemDto[] {
    if (!this.collapsedLevels.length) {
      return this.expansionRows;
    }
    const shallowest = Math.min(...this.collapsedLevels);
    return this.expansionRows.filter(row => row.level <= shallowest);
  }

  /** 被折叠隐藏的行数 */
  get hiddenRowCount(): number {
    return this.expansionRows.length - this.visibleRows.length;
  }

  isLevelCollapsed(level: number): boolean {
    return this.collapsedLevels.indexOf(level) >= 0;
  }

  toggleLevel(level: number): void {
    this.collapsedLevels = this.isLevelCollapsed(level)
      ? this.collapsedLevels.filter(item => item !== level)
      : [...this.collapsedLevels, level];
  }

  expandAllRows(): void {
    this.collapsedLevels = [];
  }

  collapseToFirstLevel(): void {
    const levels = this.expansionLevels;
    this.collapsedLevels = levels.length > 1 ? [levels[0]] : [];
  }

  get parentMaterialId(): string | null {
    return this.header ? this.header.productMaterialId : null;
  }

  /** 子件候选：排除父件本身（成环由服务端 Mes:Bom:CircularReference 兜底拦截） */
  get childMaterialOptions(): MaterialDto[] {
    const parentId = this.parentMaterialId;
    return this.materialOptions.filter(item => item.id !== parentId);
  }

  loadHeader(): void {
    if (!this.headerId) {
      return;
    }
    this.headerLoading = true;
    this.error = null;
    this.bomService
      .get(this.headerId)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: header => {
          this.header = header;
          this.headerLoading = false;
        },
        error: (err: MesApiError) => {
          this.header = null;
          this.error = err;
          this.headerLoading = false;
        },
      });
  }

  loadLines(): void {
    if (!this.headerId) {
      return;
    }
    this.linesLoading = true;
    this.linesError = null;
    this.bomService
      .getLines(this.headerId)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: list => {
          this.lines = list;
          this.linesLoading = false;
        },
        error: (err: MesApiError) => {
          this.lines = [];
          this.linesError = err;
          this.linesLoading = false;
        },
      });
  }

  loadMaterialOptions(): void {
    this.materialService
      .options(null, 200)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: list => (this.materialOptions = list),
        error: () => (this.materialOptions = []),
      });
  }

  openLineForm(): void {
    this.lineForm = createEmptyBomLine();
    this.lineFormError = null;
    this.lineFieldErrors = {};
    this.batchOpen = false;
    this.lineFormOpen = true;
  }

  cancelLineForm(): void {
    this.lineFormOpen = false;
    this.lineFormError = null;
  }

  setLineRequiredField(field: 'childMaterialId', value: string | null): void {
    this.lineForm.childMaterialId = value || '';
    if (this.lineFieldErrors[field]) {
      const next = { ...this.lineFieldErrors };
      delete next[field];
      this.lineFieldErrors = next;
    }
  }

  saveLine(): void {
    if (this.lineSaving || !this.headerId) {
      return;
    }
    const errors: Record<string, string> = {};
    if (!this.lineForm.childMaterialId) {
      errors['childMaterialId'] = '请选择子件物料';
    }
    if (!(Number(this.lineForm.quantity) > 0)) {
      errors['quantity'] = '单位用量必须大于 0';
    }
    const lossRate = Number(this.lineForm.lossRate);
    if (Number.isNaN(lossRate) || lossRate < 0 || lossRate > 1) {
      errors['lossRate'] = '损耗率取值 0~1';
    }
    const bomLevel = Number(this.lineForm.bomLevel);
    if (!Number.isInteger(bomLevel) || bomLevel < 1) {
      errors['bomLevel'] = '层级必须为正整数';
    }
    this.lineFieldErrors = errors;
    if (Object.keys(errors).length > 0) {
      return;
    }

    this.lineSaving = true;
    this.lineFormError = null;
    const payload: CreateBomLineDto = {
      childMaterialId: this.lineForm.childMaterialId,
      quantity: Number(this.lineForm.quantity),
      lossRate,
      bomLevel,
    };

    this.bomService
      .createLine(this.headerId, payload)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: created => {
          this.lineSaving = false;
          this.lineFormOpen = false;
          this.notice = `已新增明细行 ${created.childMaterialCode ?? ''}（用量 ${created.quantity}）`;
          this.afterLinesChanged();
        },
        error: (err: MesApiError) => {
          this.lineSaving = false;
          this.lineFormError = err;
        },
      });
  }

  toggleBatch(): void {
    this.batchOpen = !this.batchOpen;
    this.batchError = null;
    this.lineFormOpen = false;
  }

  /** 批量新增：每行「物料编码,用量[,损耗率][,层级]」，整体成功或整体回滚 */
  saveBatch(): void {
    if (this.batchSaving || !this.headerId) {
      return;
    }
    const trimmed = (this.batchText ?? '').trim();
    if (!trimmed) {
      this.batchError = { status: 0, code: null, message: '请先按「物料编码,用量[,损耗率][,层级]」填写至少一行' };
      return;
    }

    const items: CreateBomLineDto[] = [];
    const problems: string[] = [];
    trimmed
      .split(/\r?\n/)
      .map(line => line.trim())
      .filter(line => !!line)
      .forEach((line, index) => {
        const parts = line.split(/[,，]/).map(part => part.trim());
        const code = parts[0] ?? '';
        const quantity = Number(parts[1]);
        const lossRate = parts.length > 2 && parts[2] !== '' ? Number(parts[2]) : 0;
        const bomLevel = parts.length > 3 && parts[3] !== '' ? Number(parts[3]) : 1;
        const material = this.materialOptions.find(item => item.code === code);

        if (!material) {
          problems.push(`第 ${index + 1} 行：物料编码 ${code || '（空）'} 不存在`);
          return;
        }
        if (!(quantity > 0)) {
          problems.push(`第 ${index + 1} 行：用量必须大于 0`);
          return;
        }
        if (Number.isNaN(lossRate) || lossRate < 0 || lossRate > 1) {
          problems.push(`第 ${index + 1} 行：损耗率取值 0~1`);
          return;
        }
        if (!Number.isInteger(bomLevel) || bomLevel < 1) {
          problems.push(`第 ${index + 1} 行：层级必须为正整数`);
          return;
        }
        items.push({ childMaterialId: material.id, quantity, lossRate, bomLevel });
      });

    if (problems.length > 0) {
      this.batchError = { status: 0, code: null, message: problems.join('；') };
      return;
    }

    this.batchSaving = true;
    this.batchError = null;
    this.bomService
      .createLinesBatch(this.headerId, items)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: created => {
          this.batchSaving = false;
          this.batchOpen = false;
          this.batchText = '';
          this.notice = `已批量新增 ${created.length} 条明细行`;
          this.afterLinesChanged();
        },
        error: (err: MesApiError) => {
          this.batchSaving = false;
          this.batchError = err;
        },
      });
  }

  startEditLine(line: BomLineDto): void {
    this.editingLineId = line.id;
    this.editLine = { quantity: line.quantity, lossRate: line.lossRate, bomLevel: line.bomLevel };
    this.editError = null;
    this.confirmLineDeleteId = null;
  }

  cancelEditLine(): void {
    this.editingLineId = null;
    this.editError = null;
  }

  saveEditLine(line: BomLineDto): void {
    if (this.updatingLineId || !this.headerId) {
      return;
    }
    this.updatingLineId = line.id;
    this.editError = null;
    const payload: UpdateBomLineDto = {
      quantity: Number(this.editLine.quantity),
      lossRate: Number(this.editLine.lossRate),
      bomLevel: Number(this.editLine.bomLevel),
    };

    this.bomService
      .updateLine(this.headerId, line.id, payload)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: updated => {
          this.updatingLineId = null;
          this.editingLineId = null;
          this.notice = `已更新明细行 ${updated.childMaterialCode ?? ''}（用量 ${updated.quantity}）`;
          this.afterLinesChanged();
        },
        error: (err: MesApiError) => {
          this.updatingLineId = null;
          this.editError = err;
        },
      });
  }

  askDeleteLine(line: BomLineDto): void {
    this.confirmLineDeleteId = line.id;
    this.editingLineId = null;
    this.notice = null;
  }

  cancelDeleteLine(): void {
    this.confirmLineDeleteId = null;
  }

  confirmDeleteLine(line: BomLineDto): void {
    if (this.deletingLineId || !this.headerId) {
      return;
    }
    this.deletingLineId = line.id;
    this.bomService
      .deleteLine(this.headerId, line.id)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: () => {
          this.deletingLineId = null;
          this.confirmLineDeleteId = null;
          this.notice = `已删除明细行 ${line.childMaterialCode ?? ''}`;
          this.afterLinesChanged();
        },
        error: (err: MesApiError) => {
          this.deletingLineId = null;
          this.confirmLineDeleteId = null;
          this.linesError = err;
        },
      });
  }

  /** 多级展开预览（按头 id 展开不校验生效状态，D-M2-6） */
  runExpand(): void {
    if (this.expanding || !this.headerId) {
      return;
    }
    const maxLevel = this.expandMaxLevel === null || this.expandMaxLevel === undefined ? null : Number(this.expandMaxLevel);
    if (maxLevel !== null && (!Number.isInteger(maxLevel) || maxLevel < 1 || maxLevel > MAX_MAX_LEVEL)) {
      this.expandError = {
        status: 0,
        code: 'Mes:Bom:MaxLevelInvalid',
        message: `展开层级需为 1 到 ${MAX_MAX_LEVEL} 的整数`,
      };
      return;
    }

    this.expanding = true;
    this.expandError = null;
    const input: ExpandBomHeaderInput = { maxLevel, includeLossRate: this.expandIncludeLossRate };

    this.bomService
      .expand(this.headerId, input)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.refresh()))
      .subscribe({
        next: result => {
          this.expanding = false;
          this.expansion = result;
          this.collapsedLevels = [];
        },
        error: (err: MesApiError) => {
          this.expanding = false;
          this.expansion = null;
          this.expandError = err;
        },
      });
  }

  clearExpansion(): void {
    this.expansion = null;
    this.expandError = null;
    this.collapsedLevels = [];
    this.copyNotice = null;
  }

  /** 复制展开结果为制表符分隔文本，便于粘贴到 Excel（回归 2.2.5） */
  copyExpansion(): void {
    if (!this.expansion || !this.expansionRows.length) {
      return;
    }
    const header = ['层级', '物料编码', '物料名称', '单位', '汇总用量'].join('\t');
    const rows = this.expansionRows.map(item =>
      [item.level, item.materialCode ?? '', item.materialName ?? '', item.unit ?? '', item.totalUsage].join('\t'),
    );
    const text = [header, ...rows].join('\r\n');
    const done = () => {
      this.copyNotice = `已复制 ${rows.length} 行展开结果到剪贴板`;
      this.refresh();
    };
    const fallback = () => {
      const area = document.createElement('textarea');
      area.value = text;
      area.style.position = 'fixed';
      area.style.opacity = '0';
      document.body.appendChild(area);
      area.select();
      let copied = false;
      try {
        copied = document.execCommand('copy');
      } catch {
        copied = false;
      }
      document.body.removeChild(area);
      this.copyNotice = copied ? `已复制 ${rows.length} 行展开结果到剪贴板` : '浏览器拒绝访问剪贴板，请手动选择表格内容复制';
      this.refresh();
    };
    const clipboard = navigator.clipboard;
    if (clipboard && typeof clipboard.writeText === 'function') {
      clipboard.writeText(text).then(done, fallback);
    } else {
      fallback();
    }
  }

  statusTextOf(): string {
    return this.header ? statusLabel(this.header.status) : '—';
  }

  statusClassOf(): string {
    return this.header ? statusBadge(this.header.status) : 'text-bg-light';
  }

  errorLabel(err: MesApiError): string {
    if (err.status === 0) {
      return '前端校验';
    }
    return err.message || err.code || `HTTP ${err.status}`;
  }

  materialLabel(id: string | null): string {
    if (!id) {
      return '—';
    }
    const hit = this.materialOptions.find(item => item.id === id);
    return hit ? `${hit.code} · ${hit.name}` : id.substring(0, 8);
  }

  /** 明细变更后头级缓存字段（lineCount / lines）同步刷新 */
  private afterLinesChanged(): void {
    this.loadLines();
    this.loadHeader();
    this.clearExpansion();
  }

  /** 兜底刷新视图：兼容无 Zone 的变更检测调度 */
  private refresh(): void {
    try {
      this.cdr.detectChanges();
    } catch {
      // 视图已销毁或正处于检测周期内，交由下一轮检测处理
    }
  }
}
