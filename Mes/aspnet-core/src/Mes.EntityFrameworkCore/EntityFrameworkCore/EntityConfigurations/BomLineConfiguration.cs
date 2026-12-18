using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Boms;
using Mes.Materials;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_bom_lines BOM 明细（数据库设计.md §4.9 / §5.1）。
/// header_id 外键与级联删除已在 BomHeaderConfiguration 中定义，此处只补列、索引与子件外键。
/// </summary>
public class BomLineConfiguration : IEntityTypeConfiguration<BomLine>
{
    public void Configure(EntityTypeBuilder<BomLine> b)
    {
        b.ToTable("app_bom_lines");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_bom_lines");

        b.Property(x => x.ChildMaterialId).IsRequired();
        b.Property(x => x.Quantity).HasPrecision(18, 4).IsRequired();
        b.Property(x => x.LossRate).HasPrecision(5, 4).HasDefaultValue(0m);
        b.Property(x => x.BomLevel).HasDefaultValue(1);
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 按头取明细（详情页、展开算法入口）
        b.HasIndex(x => new { x.HeaderId, x.BomLevel }).HasDatabaseName("ix_bom_lines_header");

        // 反向查某物料被哪些 BOM 使用（物料删除前的引用校验）
        b.HasIndex(x => x.ChildMaterialId).HasDatabaseName("ix_bom_lines_child");

        // 子件物料：被引用时物料不可删（RESTRICT，M1 遗留项 1.1.10 回补依据）
        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(x => x.ChildMaterialId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
