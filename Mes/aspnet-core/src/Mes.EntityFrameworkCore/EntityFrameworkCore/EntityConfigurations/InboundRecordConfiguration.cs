using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Inventories;
using Mes.Materials;
using Mes.Warehouses;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_inbound_records 入库记录（数据库设计.md §4.15 / §5.1）。
/// warehouse_id 为推导补充列：无仓库无法定位台账行。
/// qty 恒为正，方向由本表语义表达，由 CHECK chk_inbound_qty_positive 保证。
/// </summary>
public class InboundRecordConfiguration : IEntityTypeConfiguration<InboundRecord>
{
    public void Configure(EntityTypeBuilder<InboundRecord> b)
    {
        b.ToTable("app_inbound_records", t =>
            t.HasCheckConstraint("chk_inbound_qty_positive", "qty > 0"));
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_inbound_records");

        b.Property(x => x.SourceType)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        b.Property(x => x.SourceDocNo).HasMaxLength(InboundRecord.SourceDocNoMaxLength).IsRequired();
        b.Property(x => x.MaterialId).IsRequired();
        b.Property(x => x.WarehouseId).IsRequired();
        b.Property(x => x.Qty).HasPrecision(18, 4).IsRequired();
        b.Property(x => x.BatchNo).HasMaxLength(InboundRecord.BatchNoMaxLength);
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 按工单号查入库记录（§5.1 ix_inbound_source_doc）
        b.HasIndex(x => new { x.TenantId, x.SourceDocNo })
            .HasDatabaseName("ix_inbound_source_doc");

        // 按物料查入库历史（§5.1 ix_inbound_material）
        b.HasIndex(x => new { x.TenantId, x.MaterialId })
            .HasDatabaseName("ix_inbound_material");

        // 入库物料：被引用时物料不可删（RESTRICT）
        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(x => x.MaterialId)
            .OnDelete(DeleteBehavior.Restrict);

        // 入库仓库：被引用时仓库不可删（RESTRICT）
        b.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
