using System;
using System.Threading;
using System.Threading.Tasks;

namespace Mes.Inventories;

/// <summary>
/// 库存台账加锁端口（M4-S2，《M4-S0-上下文装载与任务拆解.md》§3.6 第 1 步 / D-M4-3）。
/// 领域层只表达「按物料 + 仓库锁住唯一台账行，并取得该行的 xmin 版本」，真正的
/// <c>SELECT ... FOR UPDATE</c> 与 xmin 读取由基础设施实现（EF/PostgreSQL），
/// 锁随当前 <c>IUnitOfWork</c> 事务提交或回滚释放。
/// </summary>
public interface IInventoryLedgerLockRepository
{
    /// <summary>
    /// 锁定「物料 × 仓库」对应的台账行（不存在则返回 null，由调用方决定是建账还是报错）。
    /// 实现契约：① 与本方法调用共享同一 DbContext / 事务；② 走 <c>FOR UPDATE</c> 行级锁；
    /// ③ 返回的实体处于 EF 变更跟踪中，后续修改会带 <c>xmin</c> 乐观校验落库。
    /// </summary>
    /// <param name="materialId">物料 ID。</param>
    /// <param name="warehouseId">仓库 ID。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task<InventoryLedgerLock?> LockForUpdateAsync(
        Guid materialId,
        Guid warehouseId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 台账行加锁结果：被锁住的台账实体 + 加锁时读到的 <c>xmin</c> 版本号。
/// <see cref="RowVersion"/> 供并发排查与日志使用；EF 并发令牌本身已由映射自动参与 UPDATE。
/// </summary>
/// <param name="Ledger">被锁定的台账实体（EF 跟踪中）。</param>
/// <param name="RowVersion">加锁瞬间的行版本号 xmin。</param>
public sealed record InventoryLedgerLock(InventoryLedger Ledger, uint RowVersion);
