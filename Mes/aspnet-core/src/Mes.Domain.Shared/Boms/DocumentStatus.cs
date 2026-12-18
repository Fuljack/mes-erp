namespace Mes.Boms;

/// <summary>
/// 单据状态（数据库设计.md §3.1，对应 app_bom_headers.status 等单据类表）。
/// 列类型 varchar(16)，存枚举名称（见 API规范.md §8.1 枚举序列化约定）。
/// </summary>
public enum DocumentStatus
{
    /// <summary>草稿，可自由编辑。</summary>
    Draft = 0,

    /// <summary>待审批，已提交，不可编辑。</summary>
    PendingApproval = 1,

    /// <summary>已审批生效，不可编辑，修改需新开版本。</summary>
    Approved = 2,

    /// <summary>已完成（预留，M2 BOM 不使用）。</summary>
    Completed = 3,

    /// <summary>已作废，终态。</summary>
    Voided = 4
}
