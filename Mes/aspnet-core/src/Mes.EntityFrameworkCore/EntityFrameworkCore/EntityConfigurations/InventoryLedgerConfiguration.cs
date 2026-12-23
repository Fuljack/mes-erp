using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Inventories;
using Mes.Materials;
using Mes.Warehouses;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_inventory_ledgers 库存台账（数据库设计.md §4.14 / §5.1）。
/// 并发令牌用 PostgreSQL 系统列 xmin（UseXminAsConcurrencyToken，D-M4-3），不建列。
/// available_qty 为计算属性，此处显式忽略。
/// 唯一约束 uk_ledgers_tenant_material_warehouse 为 COALESCE 表达式部分唯一索引，
/// EF Core 无法声明表达式索引，由迁移以原生 SQL 创建（D-M4-12，写法同 app_materials）。
/// </summary>
public class InventoryLedgerConfiguration : IEntityTypeConfiguration<InventoryLedger>
{
    public void Configure(EntityTypeBuilder<InventoryLedger> b)
    {
        b.ToTable("app_inventory_ledgers", t =>
            // D-M4-9：数据库是最后一道闸，负库存直接拒绝
            t.HasCheckConstraint("chk_ledger_onhand_nonneg", "on_hand_qty >= 0"));
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_inventory_ledgers");

        b.Property(x => x.MaterialId).IsRequired();
        b.Property(x => x.WarehouseId).IsRequired();
        b.Property(x => x.OnHandQty).HasPrecision(18, 4).HasDefaultValue(0m);
        b.Property(x => x.ReservedQty).HasPrecision(18, 4).HasDefaultValue(0m);
        b.Property(x => x.LastUpdatedTime).HasColumnType("timestamptz");
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // D-M4-3：行级事务版本号 xmin 作为乐观锁令牌，与 SELECT ... FOR UPDATE 并用。
        // Npgsql 10 已移除 UseXminAsConcurrencyToken 扩展，官方等价写法为显式映射系统列：
        // 列名 xmin + 类型 xid + 值由数据库生成 + 并发令牌。xmin 是 PostgreSQL 系统列，迁移不会创建该列。
        b.Property<uint>("xmin")
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        // 可用量为 on_hand_qty - reserved_qty，不落库
        b.Ignore(x => x.AvailableQty);

        // 按仓库查库存并按数量排序、低于安全库存筛选（§5.1 ix_ledgers_warehouse_qty）
        b.HasIndex(x => new { x.TenantId, x.WarehouseId, x.OnHandQty })
            .HasDatabaseName("ix_ledgers_warehouse_qty");

        // 建账物料：被引用时物料不可删（RESTRICT）
        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(x => x.MaterialId)
            .OnDelete(DeleteBehavior.Restrict);

        // 库存归属仓库：被引用时仓库不可删（RESTRICT）
        b.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
