using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Mes.Documents;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;

namespace Mes.EntityFrameworkCore.Documents;

/// <summary>
/// 单据流水号取号的 EF/PostgreSQL 实现（M3-S2，D-M3-7）。
/// 并发口径：先 <c>INSERT ... ON CONFLICT DO NOTHING</c> 保证序列行存在，
/// 再用**单条** <c>UPDATE ... RETURNING</c> 完成「周期重置判断 + 流水 +1 + 回读」，
/// 依赖 PostgreSQL 的行级锁保证 20 并发下无重复号、无跳号（A2 / T-DOC-01）。
/// 该实现直接走原生 SQL，不经过变更跟踪，避免 EF 缓存与并发更新产生竞态。
/// </summary>
public class DocumentSequenceStore : IDocumentSequenceStore, ITransientDependency
{
    private const string EnsureRowSql = @"
INSERT INTO app_document_sequences
    (id, tenant_id, doc_type, prefix, date_format, current_no, reset_cycle,
     last_reset_date, extra_properties, concurrency_stamp, creation_time, is_deleted)
VALUES
    (@id, @tenantId, @docType, @prefix, @dateFormat, 0, @resetCycle,
     NULL, @extraProperties, @concurrencyStamp, now(), false)
ON CONFLICT DO NOTHING;";

    private const string IncrementSql = @"
UPDATE app_document_sequences
SET current_no = CASE
        WHEN @period IS NULL THEN current_no + 1
        WHEN last_reset_date IS NULL OR last_reset_date < @period THEN 1
        ELSE current_no + 1
    END,
    last_reset_date = CASE
        WHEN @period IS NULL THEN last_reset_date
        WHEN last_reset_date IS NULL OR last_reset_date < @period THEN @period
        ELSE last_reset_date
    END,
    last_modification_time = now()
WHERE doc_type = @docType
  AND tenant_id IS NOT DISTINCT FROM @tenantId
  AND is_deleted = false
RETURNING current_no;";

    private readonly MesDbContext _dbContext;
    private readonly ICurrentTenant _currentTenant;
    private readonly IGuidGenerator _guidGenerator;

    public DocumentSequenceStore(
        MesDbContext dbContext,
        ICurrentTenant currentTenant,
        IGuidGenerator guidGenerator)
    {
        _dbContext = dbContext;
        _currentTenant = currentTenant;
        _guidGenerator = guidGenerator;
    }

    /// <inheritdoc />
    public virtual async Task<long> IncrementAsync(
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

        var connection = _dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;

        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await ExecuteEnsureRowAsync(
                connection, _currentTenant.Id, docType, defaultPrefix, defaultDateFormat, resetCycle, cancellationToken);

            var period = periodStart?.Date;

            await using var command = connection.CreateCommand();
            command.CommandText = IncrementSql;
            AddParameter(command, "@docType", DbType.String, docType);
            AddParameter(command, "@tenantId", DbType.Guid, _currentTenant.Id);
            AddParameter(command, "@period", DbType.Date, period);

            var result = await command.ExecuteScalarAsync(cancellationToken);
            if (result == null || result == DBNull.Value)
            {
                throw new InvalidOperationException($"单据序列取号未返回流水号（docType={docType}）。");
            }

            return Convert.ToInt64(result);
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static async Task ExecuteEnsureRowAsync(
        DbConnection connection,
        Guid? tenantId,
        string docType,
        string defaultPrefix,
        string defaultDateFormat,
        DocumentResetCycle resetCycle,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = EnsureRowSql;
        AddParameter(command, "@id", DbType.Guid, Guid.NewGuid());
        AddParameter(command, "@tenantId", DbType.Guid, tenantId);
        AddParameter(command, "@docType", DbType.String, docType);
        AddParameter(command, "@prefix", DbType.String, defaultPrefix ?? string.Empty);
        AddParameter(
            command,
            "@dateFormat",
            DbType.String,
            string.IsNullOrWhiteSpace(defaultDateFormat) ? DocumentSequence.DefaultDateFormat : defaultDateFormat);
        AddParameter(command, "@resetCycle", DbType.String, resetCycle.ToString());
        AddParameter(command, "@extraProperties", DbType.String, "{}");
        AddParameter(command, "@concurrencyStamp", DbType.String, Guid.NewGuid().ToString("N"));

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void AddParameter(DbCommand command, string name, DbType type, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }
}
