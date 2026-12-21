namespace Mes.Documents;

/// <summary>
/// 单据序列号重置周期（数据库设计.md §4.12，对应 app_document_sequences.reset_cycle）。
/// 列类型 varchar(16)，存枚举名称，默认 Daily。
/// </summary>
public enum DocumentResetCycle
{
    /// <summary>每日按自然日重置。</summary>
    Daily = 0,

    /// <summary>每周按自然周（周一）重置。</summary>
    Weekly = 1,

    /// <summary>每月按自然月（1 日）重置。</summary>
    Monthly = 2,

    /// <summary>每年按自然年（1 月 1 日）重置。</summary>
    Yearly = 3,

    /// <summary>永不重置，连续递增。</summary>
    Never = 4
}
