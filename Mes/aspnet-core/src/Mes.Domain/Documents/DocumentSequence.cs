using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Mes.Documents;

/// <summary>
/// 单据序列（数据库设计.md §4.12，对应表 app_document_sequences）。
/// 按租户 + 单据类型唯一，承载单号前缀、日期格式、流水号与重置周期。
/// 并发取号以单条 UPDATE ... RETURNING 原子自增为准（D-M3-7），
/// 周期重置写在同一条 UPDATE 的 CASE WHEN 内；本实体的方法只表达口径，
/// 真正的原子实现由 WorkOrder/DocumentNumberGenerator（M3-S2）以 SQL 承载。
/// </summary>
public class DocumentSequence : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    /// <summary>单据类型长度上限，与 varchar(32) 对齐。</summary>
    public const int DocTypeMaxLength = 32;

    /// <summary>前缀长度上限，与 varchar(8) 对齐。</summary>
    public const int PrefixMaxLength = 8;

    /// <summary>日期格式长度上限，与 varchar(16) 对齐。</summary>
    public const int DateFormatMaxLength = 16;

    /// <summary>默认日期格式。</summary>
    public const string DefaultDateFormat = "yyyyMMdd";

    /// <summary>租户 ID，NULL 表示宿主数据。</summary>
    public Guid? TenantId { get; set; }

    /// <summary>单据类型，如 WorkOrder，租户内唯一。</summary>
    public string DocType { get; private set; } = string.Empty;

    /// <summary>单号前缀，如 WO，最长 8 字符。</summary>
    public string Prefix { get; private set; } = string.Empty;

    /// <summary>日期格式，默认 yyyyMMdd。</summary>
    public string DateFormat { get; private set; } = DefaultDateFormat;

    /// <summary>当前流水号，bigint，默认 0。</summary>
    public long CurrentNo { get; private set; }

    /// <summary>重置周期，默认 Daily。</summary>
    public DocumentResetCycle ResetCycle { get; private set; } = DocumentResetCycle.Daily;

    /// <summary>上次重置基准日；为空表示尚未重置过（首次取号按当前周期基准初始化）。</summary>
    public DateTime? LastResetDate { get; private set; }

    protected DocumentSequence()
    {
    }

    public DocumentSequence(Guid id, string docType, string prefix)
        : base(id)
    {
        ChangeDocType(docType);
        ChangePrefix(prefix);
        CurrentNo = 0;
        ResetCycle = DocumentResetCycle.Daily;
    }

    /// <summary>修改单据类型，不允许为空且不超过 32 字符。</summary>
    public virtual void ChangeDocType(string docType)
    {
        if (string.IsNullOrWhiteSpace(docType))
        {
            throw new BusinessException(MesDomainErrorCodes.Document.DocTypeRequired);
        }

        DocType = docType.Trim();
    }

    /// <summary>修改单号前缀，允许为空但不超过 8 字符。</summary>
    public virtual void ChangePrefix(string prefix)
    {
        var trimmed = (prefix ?? string.Empty).Trim();
        if (trimmed.Length > PrefixMaxLength)
        {
            throw new BusinessException(MesDomainErrorCodes.Document.DocTypeRequired)
                .WithData("maxLength", PrefixMaxLength)
                .WithData("actualLength", trimmed.Length);
        }

        Prefix = trimmed;
    }

    /// <summary>修改日期格式，不允许为空且不超过 16 字符。</summary>
    public virtual void ChangeDateFormat(string dateFormat)
    {
        var trimmed = string.IsNullOrWhiteSpace(dateFormat) ? DefaultDateFormat : dateFormat.Trim();
        if (trimmed.Length > DateFormatMaxLength)
        {
            throw new BusinessException(MesDomainErrorCodes.Document.DocTypeRequired)
                .WithData("maxLength", DateFormatMaxLength)
                .WithData("actualLength", trimmed.Length);
        }

        DateFormat = trimmed;
    }

    /// <summary>修改重置周期。</summary>
    public virtual void SetResetCycle(DocumentResetCycle resetCycle)
    {
        ResetCycle = resetCycle;
    }

    /// <summary>
    /// 判断指定周期基准日是否需要重置流水号。
    /// Never 永不重置；LastResetDate 为空视为需要初始化基准。
    /// </summary>
    public virtual bool NeedsReset(DateTime periodStart)
    {
        if (ResetCycle == DocumentResetCycle.Never)
        {
            return false;
        }

        return LastResetDate == null || LastResetDate!.Value.Date < periodStart.Date;
    }

    /// <summary>按周期基准日重置流水号（原子 SQL 版本在 UPDATE 的 CASE WHEN 内表达同一口径）。</summary>
    public virtual void ResetFor(DateTime periodStart)
    {
        CurrentNo = 0;
        LastResetDate = periodStart.Date;
    }

    /// <summary>推进流水号（原子 SQL 版本由 UPDATE ... RETURNING 回填）。</summary>
    public virtual void SetCurrentNo(long currentNo)
    {
        CurrentNo = currentNo;
    }

    /// <summary>
    /// 拼装单号：前缀 + 周期基准日按 DateFormat 格式化 + 5 位流水号（不足补零，A1 判定项）。
    /// 例：WO + 20261221 + 00001 → WO2026122100001；跨日重置后从 00001 起。
    /// </summary>
    public virtual string BuildNumber(DateTime periodStart, long currentNo)
    {
        return $"{Prefix}{periodStart.ToString(DateFormat)}{currentNo:D5}";
    }
}
