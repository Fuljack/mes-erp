namespace Mes.EntityFrameworkCore;

/// <summary>
/// PostgreSQL 集成测试基类（M4-S6）。用于必须真实数据库语义的用例：
/// 行锁 <c>FOR UPDATE</c>、<c>xmin</c> 并发令牌、多连接真并发、事务回滚。
/// <para>
/// 与 <see cref="MesEntityFrameworkCoreTestBase"/>（内存 SQLite）并存，按用例需要二选一。
/// </para>
/// </summary>
public abstract class MesPostgreSqlTestBase : MesTestBase<MesPostgreSqlTestModule>
{

}