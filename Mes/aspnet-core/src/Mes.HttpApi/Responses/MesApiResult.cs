using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Mes.Responses;

/// <summary>
/// 统一响应包装体（API规范.md §2.1）：<c>{"success":bool,"data":object|array|null,"errors":[]}</c>。
/// </summary>
public class MesApiResult<TData>
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("data")]
    public TData? Data { get; set; }

    [JsonPropertyName("errors")]
    public List<MesApiError> Errors { get; set; } = new();

    public static MesApiResult<TData> Ok(TData? data)
    {
        return new MesApiResult<TData>
        {
            Success = true,
            Data = data,
            Errors = new List<MesApiError>()
        };
    }

    public static MesApiResult<TData> Fail(params MesApiError[] errors)
    {
        return new MesApiResult<TData>
        {
            Success = false,
            Data = default,
            Errors = new List<MesApiError>(errors)
        };
    }
}

/// <summary>错误对象（API规范.md §5.1）。</summary>
public class MesApiError
{
    /// <summary>机器可读错误码，命名规则见 API规范.md §5.3。</summary>
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    /// <summary>中文可读提示，可直接展示给用户。</summary>
    [JsonPropertyName("message")]
    public string? Message { get; set; }

    /// <summary>字段级校验明细或补充信息，无则为 null。</summary>
    [JsonPropertyName("details")]
    public object? Details { get; set; }
}

/// <summary>
/// 列表接口的 data 结构（API规范.md §2.2）：<c>page / pageSize / totalCount / items</c>。
/// <c>page = SkipCount / MaxResultCount + 1</c>。
/// </summary>
public class MesPagedResult<TItem>
{
    [JsonPropertyName("page")]
    public int Page { get; set; }

    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; }

    [JsonPropertyName("totalCount")]
    public long TotalCount { get; set; }

    [JsonPropertyName("items")]
    public IReadOnlyList<TItem> Items { get; set; } = new List<TItem>();
}
