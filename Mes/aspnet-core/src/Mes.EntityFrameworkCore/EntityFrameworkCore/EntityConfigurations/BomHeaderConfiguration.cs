using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Boms;
using Mes.Materials;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_bom_headers BOM 头（数据库设计.md §4.8 / §5.1）。
/// 版本唯一索引 uk_bom_headers_tenant_product_version 与生效版本唯一索引
/// uk_bom_headers_product_approved 均为部分唯一索引，由迁移以 COALESCE 表达式手工创建，
/// 原因同 app_materials（PostgreSQL 中 NULL 互不相等）。
/// </summary>
public class BomHeaderConfiguration : IEntityTypeConfiguration<BomHeader>
{
    public void Configure(EntityTypeBuilder<BomHeader> b)
    {
        b.ToTable("app_bom_headers");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_bom_headers");

        b.Property(x => x.ProductMaterialId).IsRequired();
        b.Property(x => x.VersionNo).IsRequired().HasMaxLength(BomHeader.VersionNoMaxLength);
        b.Property(x => x.EffectiveDate).HasColumnType("date");
        // 单据状态按枚举名存 varchar(16)，见 API规范.md §8.1 / 数据库设计.md §3.1
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).HasDefaultValue(DocumentStatus.Draft);
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 按产品 + 状态筛选（配额校验、生效版本查询、列表页 status 过滤）
        b.HasIndex(x => new { x.ProductMaterialId, x.Status }).HasDatabaseName("ix_bom_headers_product_status");

        // 按生效日期取最新生效版本
        b.HasIndex(x => x.EffectiveDate).HasDatabaseName("ix_bom_headers_effective");

        // 父件（产品）物料：被引用时物料不可删（RESTRICT）
        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(x => x.ProductMaterialId)
            .OnDelete(DeleteBehavior.Restrict);

        // 聚合内子实体：明细随头级联删除（软删除由 ABP 拦截，此配置兜底物理级联）
        b.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(x => x.HeaderId)
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired();

        // 明细是聚合内子实体，读取头必须带出明细（GetAsync/Submit/Update/Delete/Expand 都依赖 header.Lines）。
        // AutoInclude 兜底：ABP 的 includeDetails 未对集合导航生成 JOIN，导致跨工作单元重新加载时明细丢失。
        b.Navigation(x => x.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .AutoInclude();
    }
}
