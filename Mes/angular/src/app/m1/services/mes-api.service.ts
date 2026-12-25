import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { AuthService } from '@abp/ng.core';
import { Observable, throwError } from 'rxjs';
import { catchError, map } from 'rxjs/operators';

import { environment } from '../../../environments/environment';
import { ListResult, MesApiError, MesEnvelope, PagedResult } from '../models/common.model';

type ParamValue = string | number | boolean;

/**
 * M1 基础数据接口访问层。
 * 统一处理：请求前缀、查询参数、`{success, data, errors}` 解包、错误标准化。
 * 仅对接《API规范.md》§8.1.1 已冻结的 27 个端点，不做字段兜底。
 */
@Injectable({ providedIn: 'root' })
export class MesApiService {
  private readonly http = inject(HttpClient);
  private readonly authService = inject(AuthService);
  private readonly baseUrl = environment.apis.default.url;

  /** 401 已触发跳转的幂等标记，避免同一页面多个并发请求重复跳转 */
  private redirectingToLogin = false;

  /** 分页列表（GET，data 为 {page,pageSize,totalCount,items}） */
  list<T>(path: string, params: Record<string, ParamValue>): Observable<PagedResult<T>> {
    return this.http
      .get<MesEnvelope<PagedResult<T>>>(this.url(path), { params: this.toHttpParams(params) })
      .pipe(
        map(body => this.unwrap<PagedResult<T>>(body)),
        catchError(error => this.raise(error)),
      );
  }

  /** 不分页列表（GET，data 为 {items}） */
  listAll<T>(path: string, params: Record<string, ParamValue> = {}): Observable<T[]> {
    return this.http
      .get<MesEnvelope<ListResult<T>>>(this.url(path), { params: this.toHttpParams(params) })
      .pipe(
        map(body => this.unwrap<ListResult<T>>(body).items ?? []),
        catchError(error => this.raise(error)),
      );
  }

  /** 单条详情（GET） */
  get<T>(path: string): Observable<T> {
    return this.http.get<MesEnvelope<T>>(this.url(path)).pipe(
      map(body => this.unwrap<T>(body)),
      catchError(error => this.raise(error)),
    );
  }

  /** 新增（POST，成功 201） */
  create<T>(path: string, body: unknown): Observable<T> {
    return this.http.post<MesEnvelope<T>>(this.url(path), body).pipe(
      map(response => this.unwrap<T>(response)),
      catchError(error => this.raise(error)),
    );
  }

  /** 全量更新（PUT，成功 200） */
  update<T>(path: string, body: unknown): Observable<T> {
    return this.http.put<MesEnvelope<T>>(this.url(path), body).pipe(
      map(response => this.unwrap<T>(response)),
      catchError(error => this.raise(error)),
    );
  }

  /** 删除（DELETE，成功 204 无响应体） */
  delete(path: string): Observable<void> {
    return this.http.delete<void>(this.url(path), { observe: 'body' }).pipe(
      map(() => undefined),
      catchError(error => this.raise(error)),
    );
  }

  private url(path: string): string {
    return `${this.baseUrl}${path}`;
  }

  private toHttpParams(params: Record<string, ParamValue>): HttpParams {
    let httpParams = new HttpParams();
    Object.keys(params).forEach(key => {
      const value = params[key];
      if (value === null || value === undefined || value === '') {
        return;
      }
      httpParams = httpParams.set(key, String(value));
    });
    return httpParams;
  }

  /** 解包统一响应包装；包装缺失时按原始 data 直接返回，避免响应体为空导致空指针 */
  private unwrap<T>(body: MesEnvelope<T> | T | null): T {
    if (body === null || body === undefined) {
      return null as unknown as T;
    }
    if (typeof body === 'object' && 'success' in (body as MesEnvelope<T>)) {
      const envelope = body as MesEnvelope<T>;
      if (envelope.success === false) {
        throw this.toApiError(400, envelope);
      }
      return envelope.data as T;
    }
    return body as T;
  }

  private raise(error: unknown): Observable<never> {
    // 注意：HttpErrorResponse 自身也带 status 字段，必须优先识别，否则会原样抛出未标准化的错误，
    // 导致组件层拿不到 code / message（表现为界面只显示「提交失败 · HTTP 409」）。
    if (error instanceof HttpErrorResponse) {
      return throwError(() => this.fromHttpError(error));
    }
    if (error && typeof error === 'object' && 'status' in (error as MesApiError)) {
      return throwError(() => error as MesApiError);
    }
    return throwError(() => this.fromHttpError(error as HttpErrorResponse));
  }

  /** 把 HTTP 错误转换为统一错误模型；兼容 §5.1 包装体与 D17 未包装的 ABP 校验错误 */
  private fromHttpError(error: HttpErrorResponse): MesApiError {
    const status = error?.status ?? 0;
    const body = error?.error;

    // 回归清单 5.1 / 5.2：会话失效（401）时统一跳转登录页，避免只弹错误文案却仍停留在业务界面。
    // 断网（status 0）不跳转，由各页面展示网络异常提示。
    if (status === 401) {
      this.redirectToLogin();
    }

    if (body && typeof body === 'object') {
      const envelope = body as MesEnvelope<unknown>;
      if (Array.isArray(envelope.errors) && envelope.errors.length > 0) {
        const first = envelope.errors[0];
        return {
          status,
          code: first.code ?? null,
          message: first.message || this.defaultMessage(status),
          details: first.details ?? envelope.errors,
        };
      }

      const abpError = (
        body as { error?: { code?: string; message?: string; validationErrors?: { message?: string }[] } }
      ).error;
      if (abpError) {
        const validationMessages = (abpError.validationErrors ?? [])
          .map(item => item?.message)
          .filter((message): message is string => !!message);
        return {
          status,
          code: abpError.code ?? null,
          message: validationMessages.length
            ? validationMessages.join('；')
            : abpError.message || this.defaultMessage(status),
          details: abpError.validationErrors ?? null,
        };
      }
    }

    if (typeof body === 'string' && body.trim()) {
      return { status, code: null, message: body };
    }

    return { status, code: null, message: this.defaultMessage(status) };
  }

  private toApiError(status: number, envelope: MesEnvelope<unknown>): MesApiError {
    const first = envelope.errors?.[0];
    return {
      status,
      code: first?.code ?? null,
      message: first?.message || this.defaultMessage(status),
      details: first?.details ?? envelope.errors,
    };
  }

  private defaultMessage(status: number): string {
    switch (status) {
      case 0:
        return '无法连接服务端，请确认后端宿主已启动（https://localhost:44334）。';
      case 401:
        return '未提供有效的访问令牌或令牌已过期，请重新登录获取 Token。';
      case 403:
        return '当前用户缺少访问该资源所需的权限点。';
      case 404:
        return '请求的资源不存在或已被删除。';
      default:
        return `请求失败（HTTP ${status}）。`;
    }
  }

  /** 跳转 AuthServer 登录页；已在登录页时不重复跳转，避免循环 */
  private redirectToLogin(): void {
    if (this.redirectingToLogin) {
      return;
    }

    const href = (window.location?.href ?? '').toLowerCase();
    if (href.includes('/account/login')) {
      return;
    }

    this.redirectingToLogin = true;
    this.authService.navigateToLogin();
  }
}
