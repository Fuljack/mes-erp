using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Boms;
using Mes.Materials;
using Mes.ProcessRoutes;
using Mes.ProductionLines;
using Mes.WorkOrders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_work_orders 生产工单（数据库设计.md §4.10 / §5.1）。
/// 唯一索引 uk_work_orders_tenant_order_no 为 COALESCE 表达式部分唯一索引，
/// 由迁移以 SQL 手工创建（PostgreSQL 中 NULL 互不相等，写法同 app_bom_headers）。
/// </summary>
public class WorkOrderConfiguration : IEntityTypeConfiguration<WorkOrder>
{
    public void Configure(EntityTypeBuilder<WorkOrder> b)
    {
        b.ToTable("app_work_orders");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_work_orders");

        b.Property(x => x.OrderNo).IsRequired().HasMaxLength(WorkOrder.OrderNoMaxLength);
        b.Property(x => x.ProductMaterialId).IsRequired();
        b.Property(x => x.BomHeaderId).IsRequired();
        b.Property(x => x.PlannedQty).HasPrecision(18, 4).IsRequired();
        b.Property(x => x.PlannedStartDate).HasColumnType("date").IsRequired();
        b.Property(x => x.PlannedEndDate).HasColumnType("date").IsRequired();
        // 工单状态按枚举名存 varchar(16)，见 API规范.md §8.1 / 数据库设计.md §3.1
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).HasDefaultValue(WorkOrderStatus.Created);
        b.Property(x => x.ActualHours).HasPrecision(18, 4).HasDefaultValue(0m);
        b.Property(x => x.ActualOutput).HasPrecision(18, 4).HasDefaultValue(0m);
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 列表页按租户 + 状态 + 计划开始日期筛选，日期倒序（§5.1 ix_work_orders_tenant_status_date）
        b.HasIndex(x => new { x.TenantId, x.Status, x.PlannedStartDate })
            .HasDatabaseName("ix_work_orders_tenant_status_date")
            .IsDescending(false, false, true);

        // 按产线查在制工单
        b.HasIndex(x => x.AssignedLineId).HasDatabaseName("ix_work_orders_line");

        // 产品物料：被引用时物料不可删（RESTRICT）
        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(x => x.ProductMaterialId)
            .OnDelete(DeleteBehavior.Restrict);

        // 锁定的 BOM 版本：不可删（RESTRICT，D-M3-3 版本追溯）
        b.HasOne<BomHeader>()
            .WithMany()
            .HasForeignKey(x => x.BomHeaderId)
            .OnDelete(DeleteBehavior.Restrict);

        // 工艺路线：可空，被引用时路线不可删（RESTRICT）
        b.HasOne<ProcessRoute>()
            .WithMany()
            .HasForeignKey(x => x.RouteId)
            .OnDelete(DeleteBehavior.Restrict);

        // 指派产线：可空（未指派时不占产线）；数据库设计.md §2.2 约定删除策略为「置空」
        b.HasOne<ProductionLine>()
            .WithMany()
            .HasForeignKey(x => x.AssignedLineId)
            .OnDelete(DeleteBehavior.SetNull);

        // 聚合内子实体：领料明细随工单级联删除
        b.HasMany(x => x.Materials)
            .WithOne()
            .HasForeignKey(x => x.WorkOrderId)
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired();

        // 聚合内子实体：报工记录随工单级联删除
        b.HasMany(x => x.Reports)
            .WithOne()
            .HasForeignKey(x => x.WorkOrderId)
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired();

        // 明细与报工是聚合内子实体，读取工单必须带出（详情三页签、完工前置校验依赖）。
        // AutoInclude 兜底跨工作单元重新加载时子集合丢失（同 BomHeader 处理）。
        b.Navigation(x => x.Materials)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();

        b.Navigation(x => x.Reports)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();
    }
}
