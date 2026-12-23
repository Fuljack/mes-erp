using Microsoft.EntityFrameworkCore;
using Mes.Boms;
using Mes.Documents;
using Mes.EntityFrameworkCore.Conventions;
using Mes.EntityFrameworkCore.EntityConfigurations;
using Mes.Inventories;
using Mes.Materials;
using Mes.ProcessRoutes;
using Mes.ProductionLines;
using Mes.Warehouses;
using Mes.Workshops;
using Mes.WorkOrders;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.FeatureManagement.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using Volo.Abp.TenantManagement;
using Volo.Abp.TenantManagement.EntityFrameworkCore;

namespace Mes.EntityFrameworkCore;

[ReplaceDbContext(typeof(IIdentityDbContext))]
[ReplaceDbContext(typeof(ITenantManagementDbContext))]
[ConnectionStringName("Default")]
public class MesDbContext :
    AbpDbContext<MesDbContext>,
    IIdentityDbContext,
    ITenantManagementDbContext
{
    /* M1 基础数据管理：五个聚合根 + 一个聚合内子实体（工序） */
    public DbSet<Material> Materials { get; set; }
    public DbSet<Warehouse> Warehouses { get; set; }
    public DbSet<Workshop> Workshops { get; set; }
    public DbSet<ProductionLine> ProductionLines { get; set; }
    public DbSet<ProcessRoute> ProcessRoutes { get; set; }

    /* M2 BOM 管理：一个聚合根（BomHeader）+ 聚合内子实体（BomLine） */
    public DbSet<BomHeader> BomHeaders { get; set; }
    public DbSet<BomLine> BomLines { get; set; }

    /* M3 生产工单管理：一个聚合根（WorkOrder）+ 两个聚合内子实体 + 单据序列 */
    public DbSet<WorkOrder> WorkOrders { get; set; }
    public DbSet<WorkOrderMaterial> WorkOrderMaterials { get; set; }
    public DbSet<WorkOrderReport> WorkOrderReports { get; set; }
    public DbSet<DocumentSequence> DocumentSequences { get; set; }

    /* M4 库存管理：台账、流水、出入库记录、库位（五张业务表，均为独立聚合根） */
    public DbSet<InventoryLedger> InventoryLedgers { get; set; }
    public DbSet<StockTransaction> StockTransactions { get; set; }
    public DbSet<InboundRecord> InboundRecords { get; set; }
    public DbSet<OutboundRecord> OutboundRecords { get; set; }
    public DbSet<WarehouseLocation> WarehouseLocations { get; set; }

    #region Entities from the modules

    /* Notice: We only implemented IIdentityDbContext and ITenantManagementDbContext
     * and replaced them for this DbContext. This allows you to perform JOIN
     * queries for the entities of these modules over the repositories easily. You
     * typically don't need that for other modules. But, if you need, you can
     * implement the DbContext interface of the needed module and use ReplaceDbContext
     * attribute just like IIdentityDbContext and ITenantManagementDbContext.
     *
     * More info: Replacing a DbContext of a module ensures that the related module
     * uses this DbContext on runtime. Otherwise, it will use its own DbContext class.
     */

    //Identity
    public DbSet<IdentityUser> Users { get; set; }
    public DbSet<IdentityRole> Roles { get; set; }
    public DbSet<IdentityClaimType> ClaimTypes { get; set; }
    public DbSet<OrganizationUnit> OrganizationUnits { get; set; }
    public DbSet<IdentitySecurityLog> SecurityLogs { get; set; }
    public DbSet<IdentityLinkUser> LinkUsers { get; set; }
    public DbSet<IdentityUserDelegation> UserDelegations { get; set; }
    public DbSet<IdentitySession> Sessions { get; set; }
    // Tenant Management
    public DbSet<Tenant> Tenants { get; set; }
    public DbSet<TenantConnectionString> TenantConnectionStrings { get; set; }

    #endregion

    public MesDbContext(DbContextOptions<MesDbContext> options)
        : base(options)
    {

    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        /* Include modules to your migration db context */

        builder.ConfigurePermissionManagement();
        builder.ConfigureSettingManagement();
        builder.ConfigureBackgroundJobs();
        builder.ConfigureAuditLogging();
        builder.ConfigureIdentity();
        builder.ConfigureOpenIddict();
        builder.ConfigureFeatureManagement();
        builder.ConfigureTenantManagement();

        /* M1 基础数据管理：六张业务表的 FluentAPI 配置 */
        builder.ApplyConfiguration(new MaterialConfiguration());
        builder.ApplyConfiguration(new WarehouseConfiguration());
        builder.ApplyConfiguration(new WorkshopConfiguration());
        builder.ApplyConfiguration(new ProductionLineConfiguration());
        builder.ApplyConfiguration(new ProcessRouteConfiguration());
        builder.ApplyConfiguration(new ProcessStepConfiguration());

        /* M2 BOM 管理：两张业务表的 FluentAPI 配置 */
        builder.ApplyConfiguration(new BomHeaderConfiguration());
        builder.ApplyConfiguration(new BomLineConfiguration());

        /* M3 生产工单管理：三张工单表 + 单据序列表的 FluentAPI 配置 */
        builder.ApplyConfiguration(new WorkOrderConfiguration());
        builder.ApplyConfiguration(new WorkOrderMaterialConfiguration());
        builder.ApplyConfiguration(new WorkOrderReportConfiguration());
        builder.ApplyConfiguration(new DocumentSequenceConfiguration());

        /* M4 库存管理：五张库存业务表的 FluentAPI 配置 */
        builder.ApplyConfiguration(new InventoryLedgerConfiguration());
        builder.ApplyConfiguration(new StockTransactionConfiguration());
        builder.ApplyConfiguration(new InboundRecordConfiguration());
        builder.ApplyConfiguration(new OutboundRecordConfiguration());
        builder.ApplyConfiguration(new WarehouseLocationConfiguration());

        /* D-M4-3：xmin 为 PostgreSQL 系统列，仅在 Npgsql 下映射为并发令牌。
           SQLite（集成测试）没有系统列，无条件映射会生成 NOT NULL 的普通列，
           插入台账时报 NOT NULL constraint failed，故按 provider 分支注册。 */
        if (Database.IsNpgsql())
        {
            builder.Entity<InventoryLedger>()
                .Property<uint>("xmin")
                .HasColumnName("xmin")
                .HasColumnType("xid")
                .ValueGeneratedOnAddOrUpdate()
                .IsConcurrencyToken();
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // 数据库设计.md §1.1：列名 snake_case，C# 侧保持 PascalCase。
        // EFCore.NamingConventions 仅提供 DbContextOptionsBuilder 级入口，
        // 此处以等价约定实现，将作用范围限定在本模块业务实体。
        configurationBuilder.Conventions.Add(_ => new SnakeCaseNamingConvention());

        base.ConfigureConventions(configurationBuilder);
    }
}
