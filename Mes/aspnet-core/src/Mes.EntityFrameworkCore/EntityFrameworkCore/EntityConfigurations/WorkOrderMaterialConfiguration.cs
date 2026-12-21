using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Boms;
using Mes.Materials;
using Mes.WorkOrders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_work_order_materials 工单领料明细（数据库设计.md §4.11 / §5.1）。
/// work_order_id 外键与级联删除已在 WorkOrderConfiguration 中定义，此处只补列、索引与来源外键。
/// 唯一索引 uk_wo_materials_order_material 由迁移以部分唯一索引 SQL 创建。
/// remaining_qty 不落库（计算属性），此处显式忽略。
/// </summary>
public class WorkOrderMaterialConfiguration : IEntityTypeConfiguration<WorkOrderMaterial>
{
    public void Configure(EntityTypeBuilder<WorkOrderMaterial> b)
    {
        b.ToTable("app_work_order_materials");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_work_order_materials");

        b.Property(x => x.BomLineId).IsRequired();
        b.Property(x => x.MaterialId).IsRequired();
        b.Property(x => x.RequiredQty).HasPrecision(18, 4).IsRequired();
        b.Property(x => x.IssuedQty).HasPrecision(18, 4).HasDefaultValue(0m);
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 剩余应领数量为 required_qty - issued_qty，不落库
        b.Ignore(x => x.RemainingQty);

        // 反向查某物料被哪些工单领用（领料汇总、M4 库存联动入口）
        b.HasIndex(x => x.MaterialId).HasDatabaseName("ix_wo_materials_material");

        // 来源 BOM 明细：被引用时明细行不可删（RESTRICT，追溯展开依据）
        b.HasOne<BomLine>()
            .WithMany()
            .HasForeignKey(x => x.BomLineId)
            .OnDelete(DeleteBehavior.Restrict);

        // 领用物料：被引用时物料不可删（RESTRICT）
        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(x => x.MaterialId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
