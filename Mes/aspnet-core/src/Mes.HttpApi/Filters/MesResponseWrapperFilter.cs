using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Mes.Responses;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Http;

namespace Mes.Filters;

/// <summary>
/// 统一响应包装过滤器（API规范.md §2）：
/// 1. 成功响应统一收敛为 <c>{success, data, errors}</c>；
/// 2. 列表响应把 ABP 的 <c>PagedResultDto</c>（totalCount + items）补齐为 <c>page / pageSize / totalCount / items</c>；
/// 3. 异常响应把 ABP 默认的 <c>RemoteServiceErrorResponse</c> 收敛为同一包装体（错误码保持 API规范.md §5.3 口径）；
/// 4. 新增（Create 类动作）成功时状态码按 API规范.md §3.1 置为 201。
/// </summary>
/// <remarks>
/// 必须实现 <see cref="IAsyncAlwaysRunResultFilter"/>：ABP 的异常处理由 <c>AbpExceptionFilter</c>
/// 在异常过滤器阶段设置 <see cref="ObjectResult"/>，而普通结果过滤器在异常场景下不会执行，
/// 导致业务异常（如重复编码 409）漏出 ABP 默认的 <c>{"error":{...}}</c> 结构（回归清单 1.4.7）。
/// </remarks>
public class MesResponseWrapperFilter : IAsyncAlwaysRunResultFilter
{
    private const int DefaultPageSize = 10;
    private const int MaxPageSize = 100;

    /// <summary>
    /// ABP 框架自身的元数据端点必须保持裸格式：@abp/ng.core 的 ConfigStateService
    /// 直接把 /api/abp/application-configuration 的响应当作 state 全量使用，
    /// 一旦被包装成 {success,data,errors}，state.localization 变为 undefined 导致前端引导失败。
    /// </summary>
    private static readonly string[] ExcludedPathPrefixes =
    {
        "/api/abp"
    };

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (IsExcludedPath(context.HttpContext.Request.Path))
        {
            await next();
            return;
        }

        if (context.Result is ObjectResult objectResult && objectResult.Value != null)
        {
            var value = objectResult.Value;

            if (IsAlreadyWrapped(value))
            {
                await next();
                return;
            }

            if (value is RemoteServiceErrorResponse errorResponse)
            {
                objectResult.Value = new MesApiResult<object?>
                {
                    Success = false,
                    Data = null,
                    Errors = ConvertErrors(errorResponse.Error)
                };

                await next();
                return;
            }

            ApplyCreateStatusCode(context, objectResult);
            objectResult.Value = MesApiResult<object?>.Ok(BuildData(value, context.HttpContext));
        }

        await next();
    }

    private static void ApplyCreateStatusCode(ResultExecutingContext context, ObjectResult objectResult)
    {
        if (objectResult.StatusCode is not null and not 200)
        {
            return;
        }

        if (!HttpMethods.IsPost(context.HttpContext.Request.Method))
        {
            return;
        }

        if (IsCreateAction(context.ActionDescriptor))
        {
            objectResult.StatusCode = StatusCodes.Status201Created;
        }
    }

    private static bool IsCreateAction(ActionDescriptor? actionDescriptor)
    {
        if (actionDescriptor?.RouteValues is null ||
            !actionDescriptor.RouteValues.TryGetValue("action", out var actionName) ||
            string.IsNullOrWhiteSpace(actionName))
        {
            return false;
        }

        return actionName!.StartsWith("Create", StringComparison.OrdinalIgnoreCase)
               || actionName!.StartsWith("Add", StringComparison.OrdinalIgnoreCase);
    }

    private static object? BuildData(object value, HttpContext httpContext)
    {
        if (value is IPagedResult<object>)
        {
            return BuildPagedData(value, httpContext);
        }

        var pagedInterface = value.GetType()
            .GetInterfaces()
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IPagedResult<>));

        return pagedInterface is null ? value : BuildPagedData(value, httpContext);
    }

    private static object BuildPagedData(object value, HttpContext httpContext)
    {
        var (skipCount, pageSize) = ResolvePaging(httpContext);

        var totalCount = (long)(value.GetType().GetProperty(nameof(IPagedResult<object>.TotalCount))?.GetValue(value) ?? 0L);
        var items = value.GetType().GetProperty(nameof(IPagedResult<object>.Items))?.GetValue(value);

        return new MesPagedResult<object?>
        {
            Page = skipCount / pageSize + 1,
            PageSize = pageSize,
            TotalCount = totalCount,
            Items = (items as System.Collections.IEnumerable)?.Cast<object?>().ToList() ?? new List<object?>()
        };
    }

    /// <summary>与 <c>MesQuerying.NormalizePaging</c> 保持同一口径：默认 10，取值区间 1–100。</summary>
    private static (int SkipCount, int PageSize) ResolvePaging(HttpContext httpContext)
    {
        var query = httpContext.Request.Query;

        var skipCount = ParseInt(query["SkipCount"].FirstOrDefault()) ?? 0;
        if (skipCount < 0)
        {
            skipCount = 0;
        }

        var pageSize = ParseInt(query["MaxResultCount"].FirstOrDefault()) ?? DefaultPageSize;
        if (pageSize <= 0)
        {
            pageSize = DefaultPageSize;
        }

        if (pageSize > MaxPageSize)
        {
            pageSize = MaxPageSize;
        }

        return (skipCount, pageSize);
    }

    private static int? ParseInt(string? raw)
    {
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }

    private static bool IsExcludedPath(PathString path)
    {
        var value = path.Value;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        foreach (var prefix in ExcludedPathPrefixes)
        {
            if (value.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAlreadyWrapped(object value)
    {
        return value.GetType().IsGenericType
               && value.GetType().GetGenericTypeDefinition() == typeof(MesApiResult<>);
    }

    private static List<MesApiError> ConvertErrors(RemoteServiceErrorInfo errorInfo)
    {
        object? details = errorInfo.Details;

        if (errorInfo.ValidationErrors is { Length: > 0 })
        {
            details = errorInfo.ValidationErrors
                .GroupBy(v => v.Members is { Length: > 0 } ? string.Join(",", v.Members) : string.Empty)
                .ToDictionary(g => g.Key, g => g.Select(v => v.Message).ToArray());
        }

        return new List<MesApiError>
        {
            new()
            {
                Code = errorInfo.Code,
                Message = errorInfo.Message,
                Details = details
            }
        };
    }
}
