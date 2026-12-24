using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Inventories;
using Mes.Materials;
using Mes.Warehouses;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_stock_transactions 库存变动流水（数据库设计.md §4.13 / §5.1）。
/// 追加型流水，永久保留；original_transaction_id 为自引用外键（RESTRICT，D-M4-4），
/// 由迁移以原生 SQL 补 ON DELETE RESTRICT 与 CHECK chk_stock_tx_reversal_ref。
/// create_time 为业务发生时间，与框架 creation_time 语义不同，两列并存。
/// </summary>
public class StockTransactionConfiguration : IEntityTypeConfiguration<StockTransaction>
{
    public void Configure(EntityTypeBuilder<StockTransaction> b)
    {
        b.ToTable("app_stock_transactions", t =>
        {
            // D-M4-9：符号规则可执行化，Adjustment / Reversal 只要求 ≠ 0
            t.HasCheckConstraint(
                "chk_stock_tx_qty_sign",
                "(transaction_type = 'Inbound' AND qty > 0) OR (transaction_type = 'Outbound' AND qty < 0) OR (transaction_type IN ('Adjustment', 'Reversal') AND qty <> 0)");

            // D-M4-4：红冲必须挂原流水，非红冲不得挂
            t.HasCheckConstraint(
                "chk_stock_tx_reversal_ref",
                "(transaction_type = 'Reversal') = (original_transaction_id IS NOT NULL)");
        });
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_stock_transactions");

        b.Property(x => x.TransactionType)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        b.Property(x => x.MaterialId).IsRequired();
        b.Property(x => x.WarehouseId).IsRequired();
        b.Property(x => x.Qty).HasPrecision(18, 4).IsRequired();
        b.Property(x => x.UnitCost).HasPrecision(18, 4);
        b.Property(x => x.ReferenceDocNo).HasMaxLength(StockTransaction.ReferenceDocNoMaxLength);
        b.Property(x => x.Reason).HasMaxLength(StockTransaction.ReasonMaxLength);
        b.Property(x => x.CreateTime).HasColumnType("timestamptz").HasDefaultValueSql("now()").IsRequired();
        b.Property(x => x.ConcurrencyStamp).HasMaxLength(40);
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);

        // 物料流水倒序与对账汇总（§5.1 ix_transactions_material_time）
        b.HasIndex(x => new { x.TenantId, x.MaterialId, x.CreateTime })
            .HasDatabaseName("ix_transactions_material_time")
            .IsDescending(false, false, true);

        // 按单据号追溯流水（§5.1 ix_transactions_ref_doc）
        b.HasIndex(x => new { x.TenantId, x.ReferenceDocNo })
            .HasDatabaseName("ix_transactions_ref_doc");

        // 流水页按类型筛选（§5.1 ix_transactions_type）
        b.HasIndex(x => new { x.TenantId, x.TransactionType, x.CreateTime })
            .HasDatabaseName("ix_transactions_type")
            .IsDescending(false, false, true);

        // 红冲时按原流水 ID 反查是否已被冲销（§5.1 ix_transactions_original，D-M4-4）
        b.HasIndex(x => x.OriginalTransactionId)
            .HasDatabaseName("ix_transactions_original");

        // 发生物料：被引用时物料不可删（RESTRICT）
        b.HasOne<Material>()
            .WithMany()
            .HasForeignKey(x => x.MaterialId)
            .OnDelete(DeleteBehavior.Restrict);

        // 发生仓库：被引用时仓库不可删（RESTRICT）
        b.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict);

        // 红冲引用：自引用外键，原流水不可删（RESTRICT，引用不可断链）
        b.HasOne<StockTransaction>()
            .WithMany()
            .HasForeignKey(x => x.OriginalTransactionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
