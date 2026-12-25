using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Materials;
using Mes.Warehouses;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_materials 物料主数据（数据库设计.md §4.1 / §5.1）。
/// 列名由 MesDbContext.ConfigureConventions 中的 snake_case 约定自动转换。
/// </summary>
public class MaterialConfiguration : IEntityTypeConfiguration<Material>
{
    public void Configure(EntityTypeBuilder<Material> b)
    {
        b.ToTable("app_materials");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_materials");

        b.Property(x => x.Code).IsRequired().HasMaxLength(32);
        b.Property(x => x.Name).IsRequired().HasMaxLength(128);
        b.Property(x => x.Spec).HasMaxLength(256);
        b.Property(x => x.Unit).IsRequired().HasMaxLength(16);
        // 枚举按名称存 varchar(32)，见 §3.4
        b.Property(x => x.Category).HasConversion<string>().HasMaxLength(32);
        b.Property(x => x.SafetyStockQty).HasPrecision(18, 4).HasDefaultValue(0m);
        b.Property(x => x.IsActive).HasDefaultValue(true);
        b.Property(x => x.ExtProperties).HasColumnType("jsonb");
        // 乐观锁并发戳：由应用层显式比对（旧值提交返回 409）；此处关闭 EF 并发令牌，
        // 避免 ABP 对 IHasConcurrencyStamp 的默认令牌映射与显式版本比对叠加导致误报冲突。
        b.Property(x => x.ConcurrencyStamp).HasMaxLength(64).IsConcurrencyToken(false);
        ApplyAuditColumnTypes(b);

        // uk_materials_tenant_code：tenant_id 置于首位；软删除记录不占用唯一性。
        // 该索引由迁移 AddTenantNullSafeUniqueIndexes 以 COALESCE 表达式手工创建：
        // PostgreSQL 中普通唯一索引不约束 NULL，宿主租户(tenant_id 为 NULL)下会出现重复编码。
        // EF 无法表达表达式索引，故此处不再声明，避免模型快照与实际库结构冲突。

        b.HasIndex(x => new { x.TenantId, x.Name }).HasDatabaseName("ix_materials_name");
        b.HasIndex(x => x.Category).HasDatabaseName("ix_materials_category");
        b.HasIndex(x => new { x.TenantId, x.IsActive }).HasDatabaseName("ix_materials_active");

        // 默认仓库：被物料引用时仓库不可删（ON DELETE RESTRICT）
        b.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.DefaultWarehouseId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ApplyAuditColumnTypes(EntityTypeBuilder<Material> b)
    {
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);
    }
}
