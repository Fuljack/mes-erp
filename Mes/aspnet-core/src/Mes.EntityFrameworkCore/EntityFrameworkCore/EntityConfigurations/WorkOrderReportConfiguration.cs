using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.ProcessRoutes;
using Mes.WorkOrders;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_work_order_reports 工单报工记录（数据库设计.md §4.12 / §5.1）。
/// work_order_id 外键与级联删除已在 WorkOrderConfiguration 中定义，此处只补列与索引。
/// reporter_id 指向 IdentityUser，跨模块不建物理外键。
/// </summary>
public class WorkOrderReportConfiguration : IEntityTypeConfiguration<WorkOrderReport>
{
    public void Configure(EntityTypeBuilder<WorkOrderReport> b)
    {
        b.ToTable("app_work_order_reports");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_work_order_reports");

        b.Property(x => x.ActualHours).HasPrecision(18, 4).HasDefaultValue(0m);
        b.Property(x => x.QualifiedQty).HasPrecision(18, 4).HasDefaultValue(0m);
        b.Property(x => x.DefectiveQty).HasPrecision(18, 4).HasDefaultValue(0m);
        b.Property(x => x.ScrapQty).HasPrecision(18, 4).HasDefaultValue(0m);
        b.Property(x => x.ReportTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 按工单取报工记录，时间倒序（详情报工页签、最近一次报工查询）
        b.HasIndex(x => new { x.WorkOrderId, x.ReportTime })
            .HasDatabaseName("ix_wo_reports_order_time")
            .IsDescending(false, true);

        // 报工工序：可空（未绑路线时按整单报工）；数据库设计.md §2.2 约定删除策略为「置空」
        b.HasOne<ProcessStep>()
            .WithMany()
            .HasForeignKey(x => x.StepId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
