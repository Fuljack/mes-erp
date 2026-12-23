using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Timing;

namespace Mes.Documents;

/// <summary>
/// 单据编号生成器（M3-S2，需求文档 §6.1 / 数据库设计.md §4.17）。
/// 职责分工：本类负责「周期基准日计算 + 序列配置读取 + 号码拼装」，
/// 原子自增交给 <see cref="IDocumentSequenceStore"/>（EF 层单条 UPDATE ... RETURNING，D-M3-7）。
/// 编号格式 <c>&lt;前缀&gt;&lt;日期&gt;&lt;5 位流水&gt;</c>：WO + 20261221 + 00001 → WO2026122100001（A1）。
/// </summary>
public class DocumentNumberGenerator : DomainService
{
    /// <summary>工单单据类型（与 app_document_sequences.doc_type 取值一致）。</summary>
    public const string WorkOrderDocType = "WorkOrder";

    /// <summary>工单号默认前缀。</summary>
    public const string WorkOrderPrefix = "WO";

    /// <summary>入库单据类型（M4-S2，数据库设计.md §4.17 doc_type 取值）。</summary>
    public const string InboundDocType = "Inbound";

    /// <summary>入库单号默认前缀（M4-S2 约定：IN + yyyyMMdd + 5 位流水）。</summary>
    public const string InboundPrefix = "IN";

    /// <summary>盘点调整单据类型（D-M4-8：不建调整单表，由 Adjustment 流水凭证承载）。</summary>
    public const string StockAdjustDocType = "StockAdjust";

    /// <summary>盘点调整单号默认前缀（D-M4-8：SA + yyyyMMdd + 5 位流水）。</summary>
    public const string StockAdjustPrefix = "SA";

    /// <summary>流水号位数，不足左侧补零（A1：5 位）。</summary>
    public const int SequenceDigits = 5;

    private readonly IRepository<DocumentSequence, Guid> _sequenceRepository;
    private readonly IDocumentSequenceStore _store;
    private readonly IClock _clock;

    public DocumentNumberGenerator(
        IRepository<DocumentSequence, Guid> sequenceRepository,
        IDocumentSequenceStore store,
        IClock clock)
    {
        _sequenceRepository = sequenceRepository;
        _store = store;
        _clock = clock;
    }

    /// <summary>
    /// 按单据类型取下一个编号。序列配置（前缀/日期格式/重置周期）存在时以其为准，
    /// 不存在时用传入默认值并按日重置（序列行由 <see cref="IDocumentSequenceStore"/> 首次取号时创建）。
    /// 生成失败（流水号非法或底层异常）统一抛 <see cref="MesDomainErrorCodes.Document.NumberGenerationFailed"/>。
    /// </summary>
    /// <param name="docType">单据类型，如 WorkOrder。</param>
    /// <param name="defaultPrefix">序列未配置时的默认前缀。</param>
    /// <param name="now">取号基准时间，缺省用 <see cref="IClock"/>（测试可注入固定时间）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public virtual async Task<string> GenerateAsync(
        string docType,
        string defaultPrefix = "",
        DateTime? now = null,
        CancellationToken cancellationToken = default)
    {
        Check.NotNullOrWhiteSpace(docType, nameof(docType));

        var sequence = await FindSequenceAsync(docType, cancellationToken);
        var cycle = sequence?.ResetCycle ?? DocumentResetCycle.Daily;
        var prefix = sequence?.Prefix ?? defaultPrefix;
        var dateFormat = sequence?.DateFormat ?? DocumentSequence.DefaultDateFormat;
        var periodStart = GetPeriodStart(cycle, now ?? _clock.Now);

        long currentNo;
        try
        {
            currentNo = await _store.IncrementAsync(
                docType,
                prefix,
                dateFormat,
                cycle,
                periodStart,
                cancellationToken);
        }
        catch (BusinessException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new BusinessException(MesDomainErrorCodes.Document.NumberGenerationFailed)
                .WithData("docType", docType)
                .WithData("message", ex.Message);
        }

        if (currentNo <= 0)
        {
            throw new BusinessException(MesDomainErrorCodes.Document.NumberGenerationFailed)
                .WithData("docType", docType)
                .WithData("currentNo", currentNo);
        }

        return BuildNumber(prefix, dateFormat, periodStart, currentNo);
    }

    /// <summary>取工单号：默认前缀 WO、按序列配置的周期重置（A1 工单号格式）。</summary>
    public virtual Task<string> GenerateWorkOrderNoAsync(
        DateTime? now = null,
        CancellationToken cancellationToken = default)
    {
        return GenerateAsync(WorkOrderDocType, WorkOrderPrefix, now, cancellationToken);
    }

    /// <summary>
    /// 取入库单号：默认前缀 IN、按序列配置的周期重置（M4-S2 完工入库 / 盘盈入库共用）。
    /// </summary>
    public virtual Task<string> GenerateInboundNoAsync(
        DateTime? now = null,
        CancellationToken cancellationToken = default)
    {
        return GenerateAsync(InboundDocType, InboundPrefix, now, cancellationToken);
    }

    /// <summary>
    /// 取盘点调整单号：默认前缀 SA（D-M4-8：调整不建单据表，该号写入流水 reference_doc_no）。
    /// </summary>
    public virtual Task<string> GenerateStockAdjustNoAsync(
        DateTime? now = null,
        CancellationToken cancellationToken = default)
    {
        return GenerateAsync(StockAdjustDocType, StockAdjustPrefix, now, cancellationToken);
    }

    /// <summary>
    /// 计算周期基准日：Daily 取当日、Weekly 取本周一、Monthly 取当月 1 日、Yearly 取当年 1 月 1 日；
    /// Never 不参与日期段，返回 null（编号为 前缀 + 流水号，避免日期段每日变化导致撞号）。
    /// </summary>
    public static DateTime? GetPeriodStart(DocumentResetCycle cycle, DateTime time)
    {
        var today = time.Date;

        return cycle switch
        {
            DocumentResetCycle.Daily => today,
            DocumentResetCycle.Weekly => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            DocumentResetCycle.Monthly => new DateTime(today.Year, today.Month, 1),
            DocumentResetCycle.Yearly => new DateTime(today.Year, 1, 1),
            DocumentResetCycle.Never => null,
            _ => today,
        };
    }

    /// <summary>
    /// 拼装编号：前缀 + 周期基准日按日期格式格式化 + 流水号（不足 5 位左补零，A1）。
    /// 周期基准日为 null（Never）时省去日期段。
    /// </summary>
    public static string BuildNumber(string prefix, string dateFormat, DateTime? periodStart, long currentNo)
    {
        var number = currentNo.ToString($"D{SequenceDigits}");
        return periodStart == null
            ? $"{prefix}{number}"
            : $"{prefix}{periodStart.Value.ToString(dateFormat)}{number}";
    }

    /// <summary>按单据类型取序列配置，不存在返回 null（租户过滤由仓储自动完成）。</summary>
    protected virtual async Task<DocumentSequence?> FindSequenceAsync(string docType, CancellationToken cancellationToken)
    {
        var sequences = await _sequenceRepository.GetListAsync(
            s => s.DocType == docType,
            cancellationToken: cancellationToken);

        return sequences
            .OrderByDescending(s => s.LastResetDate ?? DateTime.MinValue)
            .ThenByDescending(s => s.CreationTime)
            .FirstOrDefault();
    }
}
