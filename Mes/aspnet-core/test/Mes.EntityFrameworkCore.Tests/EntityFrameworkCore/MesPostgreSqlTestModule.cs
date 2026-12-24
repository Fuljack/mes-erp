using System;
using Mes.EntityFrameworkCore.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.PostgreSql;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;

namespace Mes.EntityFrameworkCore;

/// <summary>
/// PostgreSQL 集成测试基建（M4-S6，《测试策略.md》§5.1 / §5.3 / 6.3 T-INV-03）。
/// <para>
/// 与 <see cref="MesEntityFrameworkCoreTestModule"/>（内存 SQLite）并存，专供必须真实数据库语义的用例：
/// SQLite 没有 <c>FOR UPDATE</c>、没有 <c>xmin</c> 系统列、也不支持多连接真并发，因此
/// <see cref="InventoryLedgerLockRepository"/> 在 SQLite 下退化为「只读不加锁」，
/// 无法验证 D-M4-3 的「悲观锁 + 乐观校验」双闸。
/// </para>
/// <para>
/// 隔离口径（D-M4-3 补充裁定）：
/// ① 使用 <c>docker-compose</c> 中已有的 PostgreSQL 15 实例（<c>mes-postgres</c>），独立库
/// <c>mes_test</c>，绝不触碰开发库 <c>Mes</c>；库不存在时自动创建，表结构走真实迁移
/// （<see cref="Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.Migrate"/>），
/// 顺带验证迁移在 PostgreSQL 上的可执行性。
/// ② 用例之间以「随机业务编码 + 随机仓库」隔离，不使用外层事务包裹：并发用例必须各自提交，
/// 外层回滚事务会吞掉行锁与 xmin 对比的真实形态。
/// ③ 与 SQLite 用例共用同一 xUnit Collection，保持串行，避免两条基建互相争用连接。
/// </para>
/// <para>
/// 连接串可用环境变量 <c>MES_TEST_PG_CONNECTION</c> 覆盖（CI 或换端口时使用），
/// 缺省指向本机 5432 的 <c>mes_test</c>。
/// </para>
/// </summary>
[DependsOn(
    typeof(MesApplicationTestModule),
    typeof(MesEntityFrameworkCoreModule),
    typeof(AbpEntityFrameworkCorePostgreSqlModule)
    )]
public class MesPostgreSqlTestModule : AbpModule
{
    /// <summary>独立测试库名，与开发库 <c>Mes</c> 隔离（《测试策略.md》§5.1）。</summary>
    public const string TestDatabaseName = "mes_test";

    /// <summary>缺省测试连接串，账号与 <c>Mes/docker-compose.yml</c> 中的容器一致。</summary>
    public const string DefaultConnectionString =
        "Host=localhost;Port=5432;Database=" + TestDatabaseName + ";User ID=postgres;Password=1q2w3E*";

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<FeatureManagementOptions>(options =>
        {
            options.SaveStaticFeaturesToDatabase = false;
            options.IsDynamicFeatureStoreEnabled = false;
        });
        Configure<PermissionManagementOptions>(options =>
        {
            options.SaveStaticPermissionsToDatabase = false;
            options.IsDynamicPermissionStoreEnabled = false;
        });
        Configure<SettingManagementOptions>(options =>
        {
            options.SaveStaticSettingsToDatabase = false;
            options.IsDynamicSettingStoreEnabled = false;
        });

        // 注意：此处**不**调用 AddAlwaysDisableUnitOfWorkTransaction()。
        // SQLite 基建禁事务是因为内存库单连接；PostgreSQL 用例必须走真实事务，
        // 否则 FOR UPDATE 的锁在语句结束即释放，xmin 并发校验失去意义（D-M4-3）。
        var connectionString = ResolveConnectionString();

        EnsureDatabaseExists(connectionString);
        ApplyMigrations(connectionString);

        context.Services.Configure<AbpDbConnectionOptions>(options =>
        {
            options.ConnectionStrings.Default = connectionString;
        });

        context.Services.Configure<AbpDbContextOptions>(options =>
        {
            options.Configure(context =>
            {
                context.UseNpgsql();
            });
        });
    }

    private static string ResolveConnectionString()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("MES_TEST_PG_CONNECTION");
        return string.IsNullOrWhiteSpace(fromEnvironment) ? DefaultConnectionString : fromEnvironment;
    }

    /// <summary>连接 <c>postgres</c> 维护库，若目标库不存在则创建（幂等）。</summary>
    private static void EnsureDatabaseExists(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var databaseName = builder.Database;

        if (string.IsNullOrWhiteSpace(databaseName))
        {
            throw new AbpException("MES_TEST_PG_CONNECTION 必须显式指定 Database（测试库名）。");
        }

        builder.Database = "postgres";

        using var connection = new NpgsqlConnection(builder.ConnectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM pg_database WHERE datname = @name";
        command.Parameters.AddWithValue("name", databaseName);

        if (command.ExecuteScalar() != null)
        {
            return;
        }

        command.Parameters.Clear();
        command.CommandText = $"CREATE DATABASE {QuoteIdentifier(databaseName)}";
        command.ExecuteNonQuery();
    }

    /// <summary>对测试库执行真实迁移，验证迁移脚本在 PostgreSQL 上可落地。</summary>
    private static void ApplyMigrations(string connectionString)
    {
        var options = new DbContextOptionsBuilder<MesDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        using var dbContext = new MesDbContext(options);
        dbContext.Database.Migrate();
    }

    private static string QuoteIdentifier(string identifier)
    {
        return "\"" + identifier.Replace("\"", "\"\"") + "\"";
    }
}