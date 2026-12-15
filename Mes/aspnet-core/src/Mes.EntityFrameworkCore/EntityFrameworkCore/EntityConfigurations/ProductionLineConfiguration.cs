using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.ProductionLines;
using Mes.Workshops;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_production_lines 产线（数据库设计.md §4.5 / §5.1）。
/// 产线名称在所属车间内唯一，所属车间不可删（RESTRICT）。
/// </summary>
public class ProductionLineConfiguration : IEntityTypeConfiguration<ProductionLine>
{
    public void Configure(EntityTypeBuilder<ProductionLine> b)
    {
        b.ToTable("app_production_lines");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_production_lines");

        b.Property(x => x.Name).IsRequired().HasMaxLength(64);
        b.Property(x => x.WorkshopId).IsRequired();
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 同租户、同车间下产线名称唯一
        b.HasIndex(x => new { x.TenantId, x.WorkshopId, x.Name })
            .IsUnique()
            .HasDatabaseName("uk_lines_tenant_workshop_name")
            .HasFilter("is_deleted = false");

        b.HasIndex(x => x.WorkshopId).HasDatabaseName("ix_lines_workshop");

        // 所属车间：存在产线时车间不可删（RESTRICT）
        b.HasOne<Workshop>()
            .WithMany()
            .HasForeignKey(x => x.WorkshopId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
