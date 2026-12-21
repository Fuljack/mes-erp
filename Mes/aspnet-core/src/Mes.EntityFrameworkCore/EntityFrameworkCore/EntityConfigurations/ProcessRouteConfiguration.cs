using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Materials;
using Mes.ProcessRoutes;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_process_routes 工艺路线（数据库设计.md §4.6 / §5.1）。
/// 聚合根与 ProcessStep 内子实体的关系在此配置：route_id 级联删除。
/// </summary>
public class ProcessRouteConfiguration : IEntityTypeConfiguration<ProcessRoute>
{
    public void Configure(EntityTypeBuilder<ProcessRoute> b)
    {
        b.ToTable("app_process_routes");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_process_routes");

        b.Property(x => x.ProductMaterialId).IsRequired();
        b.Property(x => x.Name).IsRequired().HasMaxLength(64);
        b.Property(x => x.Description).HasMaxLength(512);
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 路线名称租户内唯一：uk_routes_tenant_name 由迁移 AddTenantNullSafeUniqueIndexes
        // 以 COALESCE 表达式手工创建，原因同 app_materials。

        // 按产品查路线；同一物料允许多条路线，故不建以该列开头的唯一索引
        b.HasIndex(x => x.ProductMaterialId).HasDatabaseName("ix_routes_material");

        // 路线所属产品物料：被引用时物料不可删（RESTRICT）
        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(x => x.ProductMaterialId)
            .OnDelete(DeleteBehavior.Restrict);

        // 聚合内子实体：工序随路线级联删除
        b.HasMany(x => x.Steps)
            .WithOne()
            .HasForeignKey(x => x.RouteId)
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired();

        // 工序是聚合内子实体：报工校验（EnsureStepBelongsToRouteAsync）与完工前置校验
        // （工序是否全部报工）都依赖 Steps 一并带出。ABP 的 includeDetails 不对集合导航生成 JOIN，
        // 故与 BomHeader / WorkOrder 保持一致，用 AutoInclude 兜底跨工作单元重新加载。
        b.Navigation(x => x.Steps)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();
    }
}
