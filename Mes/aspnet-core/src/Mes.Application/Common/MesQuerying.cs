using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Linq.Expressions;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Validation;

namespace Mes.Common;

/// <summary>
/// 列表查询通用口径（API规范.md §4.1 通用参数、§4.2 字段白名单）。
/// </summary>
internal static class MesQuerying
{
    /// <summary>默认每页条数（API规范.md §4.1）。</summary>
    public const int DefaultPageSize = 10;

    /// <summary>每页条数上限（API规范.md §4.1：超出按 100 截断）。</summary>
    public const int MaxPageSize = 100;

    /// <summary>
    /// 归一化分页参数：MaxResultCount 缺省或非正数时取 10，超出 100 按 100 截断；SkipCount 不得为负。
    /// </summary>
    public static (int SkipCount, int MaxResultCount) NormalizePaging(PagedResultRequestDto input)
    {
        var maxResultCount = input.MaxResultCount <= 0
            ? DefaultPageSize
            : Math.Min(input.MaxResultCount, MaxPageSize);

        var skipCount = input.SkipCount < 0 ? 0 : input.SkipCount;

        return (skipCount, maxResultCount);
    }

    /// <summary>
    /// 归一化关键字：去除首尾空白并转为小写，配合 EF 的 ToLower 实现大小写不敏感包含匹配。
    /// </summary>
    public static string? NormalizeFilter(string? filter)
    {
        return string.IsNullOrWhiteSpace(filter) ? null : filter!.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// 解析 Sorting 参数，格式为 <c>field [asc|desc][,field [asc|desc]]</c>。
    /// </summary>
    public static IReadOnlyList<(string Field, bool Descending)> ParseSorting(string? sorting)
    {
        var items = new List<(string Field, bool Descending)>();

        if (string.IsNullOrWhiteSpace(sorting))
        {
            return items;
        }

        foreach (var part in sorting!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tokens = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (tokens.Length == 0 || tokens.Length > 2)
            {
                throw InvalidSorting(part);
            }

            var descending = false;

            if (tokens.Length == 2)
            {
                if (tokens[1].Equals("desc", StringComparison.OrdinalIgnoreCase))
                {
                    descending = true;
                }
                else if (!tokens[1].Equals("asc", StringComparison.OrdinalIgnoreCase))
                {
                    throw InvalidSorting(part);
                }
            }

            items.Add((tokens[0], descending));
        }

        return items;
    }

    /// <summary>
    /// 构造排序参数非法的业务异常（HTTP 400）。
    /// 改用 BusinessException 而非 AbpValidationException：后者经 ABP 转换后 message 会被
    /// 统一替换为「您的请求无效！」，原始提示丢失（回归清单 1.4.9 要求提示「不支持的排序字段：xxx」）。
    /// </summary>
    public static BusinessException InvalidSorting(string field)
    {
        return new BusinessException(MesDomainErrorCodes.Querying.InvalidSorting)
            .WithData("field", field);
    }
}

/// <summary>
/// 排序表达式扩展：支持在白名单校验通过后按多字段依次排序。
/// </summary>
internal static class MesOrderingExtensions
{
    /// <summary>
    /// 应用一个排序字段；<paramref name="ordered"/> 为 null 时作为首个排序键，否则追加为次级排序键。
    /// </summary>
    public static IOrderedQueryable<T> ApplyOrder<T, TKey>(
        this IQueryable<T> query,
        IOrderedQueryable<T>? ordered,
        Expression<Func<T, TKey>> keySelector,
        bool descending)
    {
        if (ordered == null)
        {
            return descending ? query.OrderByDescending(keySelector) : query.OrderBy(keySelector);
        }

        return descending ? ordered.ThenByDescending(keySelector) : ordered.ThenBy(keySelector);
    }
}
