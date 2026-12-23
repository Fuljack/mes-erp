using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mes.Documents;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Mes.EntityFrameworkCore.Documents;

/// <summary>
/// <see cref="IDocumentSequenceStore"/> 的内存实现，用于 EF/SQLite 集成测试。
/// 真实实现 <c>DocumentSequenceStore</c> 走 PostgreSQL 专用 SQL（<c>ON CONFLICT</c> / <c>now()</c> /
/// <c>UPDATE ... RETURNING</c>，D-M3-7），SQLite 无法执行；本替身只保留「按周期重置 + 递增」语义，
/// 并发原子性由 M3 的 PostgreSQL 专项测试与领域层假存储单测覆盖，不在 SQLite 层重复验证。
/// 以 <c>ReplaceServices = true</c> 覆盖生产实现，测试程序集自动扫描注册。
/// </summary>
[Dependency(ReplaceServices = true)]
public class InMemoryDocumentSequenceStore : IDocumentSequenceStore, ISingletonDependency
{
    private readonly Dictionary<string, long> _counters = new();
    private readonly object _syncRoot = new();
    private readonly ICurrentTenant _currentTenant;

    public InMemoryDocumentSequenceStore(ICurrentTenant currentTenant)
    {
        _currentTenant = currentTenant;
    }

    /// <inheritdoc />
    public Task<long> IncrementAsync(
        string docType,
        string defaultPrefix,
        string defaultDateFormat,
        DocumentResetCycle resetCycle,
        DateTime? periodStart,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(docType))
        {
            throw new ArgumentException("docType 不能为空", nameof(docType));
        }

        var key = string.Join(
            ':',
            _currentTenant?.Id?.ToString() ?? "host",
            docType,
            resetCycle.ToString(),
            periodStart?.ToString("yyyyMMdd") ?? "none");

        lock (_syncRoot)
        {
            _counters.TryGetValue(key, out var current);
            current++;
            _counters[key] = current;
            return Task.FromResult(current);
        }
    }
}
