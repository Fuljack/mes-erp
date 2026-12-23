using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Inventories;
using Mes.Warehouses;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_warehouse_locations 库位（数据库设计.md §4.3 / §5.1）。
/// D-M4-2：仅作主数据，台账与流水不含 location_id。
/// 唯一约束 uk_locations_tenant_warehouse_code 为 COALESCE 表达式部分唯一索引
/// （同一仓库内编码查重、NULL 租户互不相等），由迁移以原生 SQL 创建。
/// </summary>
public class WarehouseLocationConfiguration : IEntityTypeConfiguration<WarehouseLocation>
{
    public void Configure(EntityTypeBuilder<WarehouseLocation> b)
    {
        b.ToTable("app_warehouse_locations");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_warehouse_locations");

        b.Property(x => x.WarehouseId).IsRequired();
        b.Property(x => x.Code).HasMaxLength(WarehouseLocation.CodeMaxLength).IsRequired();
        b.Property(x => x.Name).HasMaxLength(WarehouseLocation.NameMaxLength);
        b.Property(x => x.IsActive).HasDefaultValue(true);
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 索引只有 uk_locations_tenant_warehouse_code（COALESCE 表达式部分唯一索引，迁移 SQL 创建），
        // 不额外建普通索引，保持 §5.1 的 11 条口径。

        // 所属仓库：库位随仓库存在，被引用时仓库不可删（RESTRICT，§2.2）
        b.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
