using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Workshops;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_workshops 车间（数据库设计.md §4.4 / §5.1）。
/// </summary>
public class WorkshopConfiguration : IEntityTypeConfiguration<Workshop>
{
    public void Configure(EntityTypeBuilder<Workshop> b)
    {
        b.ToTable("app_workshops");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_workshops");

        b.Property(x => x.Name).IsRequired().HasMaxLength(64);
        b.Property(x => x.Location).HasMaxLength(128);
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 车间名称租户内唯一
        b.HasIndex(x => new { x.TenantId, x.Name })
            .IsUnique()
            .HasDatabaseName("uk_workshops_tenant_name")
            .HasFilter("is_deleted = false");
    }
}
