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
        ApplyAuditColumnTypes(b);

        // uk_materials_tenant_code：tenant_id 置于首位；软删除记录不占用唯一性
        b.HasIndex(x => new { x.TenantId, x.Code })
            .IsUnique()
            .HasDatabaseName("uk_materials_tenant_code")
            .HasFilter("is_deleted = false");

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
