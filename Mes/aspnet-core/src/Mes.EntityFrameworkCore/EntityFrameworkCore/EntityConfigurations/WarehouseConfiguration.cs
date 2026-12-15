using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Warehouses;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_warehouses 仓库（数据库设计.md §4.2 / §5.1）。
/// 自引用父子仓库，存在下级仓库时不可删（RESTRICT）。
/// </summary>
public class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> b)
    {
        b.ToTable("app_warehouses");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_warehouses");

        b.Property(x => x.Code).IsRequired().HasMaxLength(32);
        b.Property(x => x.Name).IsRequired().HasMaxLength(64);
        b.Property(x => x.Location).HasMaxLength(128);
        b.Property(x => x.IsActive).HasDefaultValue(true);
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        b.HasIndex(x => new { x.TenantId, x.Code })
            .IsUnique()
            .HasDatabaseName("uk_warehouses_tenant_code")
            .HasFilter("is_deleted = false");

        b.HasIndex(x => x.ParentId).HasDatabaseName("ix_warehouses_parent");

        // 父子仓库自引用：存在下级仓库时上级不可删（RESTRICT）
        b.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
