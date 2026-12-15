using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.ProcessRoutes;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_process_steps 工序（数据库设计.md §4.7 / §5.1）。
/// 聚合内子实体：不单独提供仓储，关系已在 ProcessRouteConfiguration 中配置。
/// </summary>
public class ProcessStepConfiguration : IEntityTypeConfiguration<ProcessStep>
{
    public void Configure(EntityTypeBuilder<ProcessStep> b)
    {
        b.ToTable("app_process_steps");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_process_steps");

        b.Property(x => x.RouteId).IsRequired();
        b.Property(x => x.SequenceNo).IsRequired();
        b.Property(x => x.StepName).IsRequired().HasMaxLength(64);
        // 工时特例：numeric(10,2)，见 §1.3
        b.Property(x => x.StandardHours).HasPrecision(10, 2).HasDefaultValue(0m);
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 路线内工序序号唯一；同时承担 §5.1 中 ix_steps_route_seq 的按路线取工序（升序）用途。
        // 说明：§5.1 的 uk_steps_route_seq 与 ix_steps_route_seq 列组合均为 (route_id, sequence_no)，
        // EF Core 对同一实体的相同属性组合只维护一个索引，且唯一索引已完全覆盖该查询模式，
        // 故合并为 uk_steps_route_seq，不再重复创建同列普通索引。
        b.HasIndex(x => new { x.RouteId, x.SequenceNo })
            .IsUnique()
            .HasDatabaseName("uk_steps_route_seq")
            .HasFilter("is_deleted = false");
    }
}
