using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Mes.Inventories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Mes.EntityFrameworkCore.Repositories;

/// <summary>
/// 库存台账加锁的 EF/PostgreSQL 实现（M4-S2，§3.6 第 1 步，D-M4-3）。
/// <para>
/// 并发口径：先按「物料 × 仓库」取出被 EF 跟踪的台账实体，再用裸 SQL
/// <c>SELECT xmin FROM app_inventory_ledgers WHERE id = @id FOR UPDATE</c> 锁住该行并读回 xmin；
/// 加锁后 <c>ReloadAsync</c> 刷新实体，确保领域层拿到的是最新已提交值（不是更早查询的缓存）。
/// 后续台账更新由 EF 以 xmin 作为并发令牌，生成 <c>UPDATE ... WHERE id=@id AND xmin=@old</c>，
/// 与行锁形成「悲观锁 + 乐观校验」双闸。
/// </para>
/// <para>
/// 事务要求：<c>FOR UPDATE</c> 的锁在事务结束时释放。调用方通常已处于 ABP 事务性 UoW 中；
/// 若当前没有事务，本实现会主动开启一个，保证锁覆盖整个 UoW 生命周期。
/// </para>
/// </summary>
public class InventoryLedgerLockRepository : IInventoryLedgerLockRepository, ITransientDependency
{
    /// <summary>锁行并读回行版本号（xmin 转文本避免 uint 溢出风险）。</summary>
    private const string LockRowSql = @"
SELECT xmin::text
FROM app_inventory_ledgers
WHERE id = @id
  AND is_deleted = false
FOR UPDATE;";

    private readonly MesDbContext _dbContext;

    public InventoryLedgerLockRepository(MesDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    /// <inheritdoc />
    public virtual async Task<InventoryLedgerLock?> LockForUpdateAsync(
        Guid materialId,
        Guid warehouseId,
        CancellationToken cancellationToken = default)
    {
        // 先确保处于事务中，锁才能覆盖到 UoW 提交/回滚
        if (_dbContext.Database.CurrentTransaction == null)
        {
            await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }

        var ledger = await _dbContext.InventoryLedgers
            .FirstOrDefaultAsync(
                l => l.MaterialId == materialId && l.WarehouseId == warehouseId,
                cancellationToken);

        if (ledger == null)
        {
            return null;
        }

        var rowVersion = await LockRowAsync(ledger.Id, cancellationToken);

        // FOR UPDATE 之后回读：EF 实体可能来自加锁前的较早查询
        await _dbContext.Entry(ledger).ReloadAsync(cancellationToken);

        return new InventoryLedgerLock(ledger, rowVersion);
    }

    /// <summary>对指定台账行加 <c>FOR UPDATE</c> 行锁，返回行版本号 xmin。</summary>
    protected virtual async Task<uint> LockRowAsync(Guid ledgerId, CancellationToken cancellationToken)
    {
        var connection = _dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;

        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = LockRowSql;
            command.Transaction = _dbContext.Database.CurrentTransaction?.GetDbTransaction();

            var parameter = command.CreateParameter();
            parameter.ParameterName = "id";
            parameter.Value = ledgerId;
            command.Parameters.Add(parameter);

            var scalar = await command.ExecuteScalarAsync(cancellationToken);

            return uint.TryParse(scalar?.ToString(), out var rowVersion) ? rowVersion : 0u;
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }
}
