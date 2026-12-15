using System.Text.Json;
using System.Threading.Tasks;
using Mes.Responses;
using Microsoft.AspNetCore.Http;

namespace Mes.Middleware;

/// <summary>
/// 认证/授权中间件产生的 401、403 响应体为空（由认证处理器直接短路），
/// 此中间件在响应未写出时补写统一包装体，保证前端只处理一种响应结构（API规范.md §2.1 / §5.2）。
/// </summary>
public class MesStatusCodeBodyMiddleware
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private static readonly MesApiError UnauthenticatedError = new()
    {
        Code = null,
        Message = "未提供有效的访问令牌或令牌已过期，请重新登录获取 Token。",
        Details = null
    };

    private static readonly MesApiError ForbiddenError = new()
    {
        Code = null,
        Message = "当前用户缺少访问该资源所需的权限点。",
        Details = null
    };

    private readonly RequestDelegate _next;

    public MesStatusCodeBodyMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        await _next(context);

        if (context.Response.HasStarted)
        {
            return;
        }

        MesApiError? error = context.Response.StatusCode switch
        {
            StatusCodes.Status401Unauthorized => UnauthenticatedError,
            StatusCodes.Status403Forbidden => ForbiddenError,
            _ => null
        };

        if (error is null || context.Response.ContentLength is > 0)
        {
            return;
        }

        if (context.Response.ContentType is not null)
        {
            return;
        }

        var body = new MesApiResult<object?>
        {
            Success = false,
            Data = null,
            Errors = { error }
        };

        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(JsonSerializer.Serialize(body, SerializerOptions));
    }
}
