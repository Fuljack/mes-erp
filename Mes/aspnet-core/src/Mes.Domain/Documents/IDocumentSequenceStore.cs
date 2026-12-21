using System;
using System.Threading;
using System.Threading.Tasks;

namespace Mes.Documents;

/// <summary>
/// 单据流水号取号端口（M3-S2）。领域层只表达取号口径，
/// 真正的原子自增由基础设施实现：单条 <c>UPDATE ... RETURNING</c> 内完成周期重置与 +1（D-M3-7），
/// 并发下不允许出现重复号或跳号（T-DOC-01 / A2）。
/// </summary>
public interface IDocumentSequenceStore
{
    /// <summary>
    /// 取下一个流水号。实现契约：
    /// ① 按当前租户 + <paramref name="docType"/> 定位序列行，不存在则按传入的默认前缀/日期格式/重置周期创建；
    /// ② 若 <c>last_reset_date</c> 为空或早于 <paramref name="periodStart"/>，先将流水重置为 0；
    /// ③ 流水 +1 并以 <c>UPDATE ... RETURNING</c> 原子回填，返回自增后的流水号；
    /// ④ <paramref name="resetCycle"/> 为 <see cref="DocumentResetCycle.Never"/> 时不做周期重置（<paramref name="periodStart"/> 传 null）。
    /// </summary>
    /// <param name="docType">单据类型，如 WorkOrder。</param>
    /// <param name="defaultPrefix">序列不存在时的默认前缀，如 WO。</param>
    /// <param name="defaultDateFormat">序列不存在时的默认日期格式，如 yyyyMMdd。</param>
    /// <param name="resetCycle">重置周期。</param>
    /// <param name="periodStart">周期基准日；Never 周期为 null。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>自增后的流水号（从 1 开始）。</returns>
    Task<long> IncrementAsync(
        string docType,
        string defaultPrefix,
        string defaultDateFormat,
        DocumentResetCycle resetCycle,
        DateTime? periodStart,
        CancellationToken cancellationToken = default);
}
