using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Inventories;
using Mes.Materials;
using Mes.Warehouses;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_outbound_records 出库记录（数据库设计.md §4.16 / §5.1）。
/// warehouse_id 为推导补充列：无仓库无法定位台账行。
/// qty 恒为正，方向由本表语义表达，由 CHECK chk_outbound_qty_positive 保证。
/// </summary>
public class OutboundRecordConfiguration : IEntityTypeConfiguration<OutboundRecord>
{
    public void Configure(EntityTypeBuilder<OutboundRecord> b)
    {
        b.ToTable("app_outbound_records", t =>
            t.HasCheckConstraint("chk_outbound_qty_positive", "qty > 0"));
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_outbound_records");

        b.Property(x => x.TargetType)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        b.Property(x => x.TargetDocNo).HasMaxLength(OutboundRecord.TargetDocNoMaxLength).IsRequired();
        b.Property(x => x.MaterialId).IsRequired();
        b.Property(x => x.WarehouseId).IsRequired();
        b.Property(x => x.Qty).HasPrecision(18, 4).IsRequired();
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 按工单号查出库记录（§5.1 ix_outbound_target_doc）
        b.HasIndex(x => new { x.TenantId, x.TargetDocNo })
            .HasDatabaseName("ix_outbound_target_doc");

        // 按物料查出库历史（§5.1 ix_outbound_material）
        b.HasIndex(x => new { x.TenantId, x.MaterialId })
            .HasDatabaseName("ix_outbound_material");

        // 出库物料：被引用时物料不可删（RESTRICT）
        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(x => x.MaterialId)
            .OnDelete(DeleteBehavior.Restrict);

        // 出库仓库：被引用时仓库不可删（RESTRICT）
        b.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
