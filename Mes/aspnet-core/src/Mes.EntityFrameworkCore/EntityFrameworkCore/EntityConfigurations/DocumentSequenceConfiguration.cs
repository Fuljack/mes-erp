using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mes.Documents;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Mes.EntityFrameworkCore.EntityConfigurations;

/// <summary>
/// app_document_sequences 单据序列（数据库设计.md §4.12 / §5.1）。
/// 唯一索引 uk_document_sequences_tenant_doc_type 为 COALESCE 表达式部分唯一索引，
/// 由迁移以 SQL 手工创建；并发取号依赖单条 UPDATE ... RETURNING（D-M3-7）。
/// </summary>
public class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> b)
    {
        b.ToTable("app_document_sequences");
        b.ConfigureByConvention();

        b.HasKey(x => x.Id).HasName("pk_app_document_sequences");

        b.Property(x => x.DocType).IsRequired().HasMaxLength(DocumentSequence.DocTypeMaxLength);
        b.Property(x => x.Prefix).IsRequired().HasMaxLength(DocumentSequence.PrefixMaxLength);
        b.Property(x => x.DateFormat)
            .IsRequired()
            .HasMaxLength(DocumentSequence.DateFormatMaxLength)
            .HasDefaultValue(DocumentSequence.DefaultDateFormat);
        b.Property(x => x.CurrentNo).HasDefaultValue(0L);
        b.Property(x => x.ResetCycle)
            .HasConversion<string>()
            .HasMaxLength(16)
            .HasDefaultValue(DocumentResetCycle.Daily);
        b.Property(x => x.LastResetDate).HasColumnType("date");
        b.Property(x => x.CreationTime).HasColumnType("timestamptz").HasDefaultValueSql("now()");
        b.Property(x => x.LastModificationTime).HasColumnType("timestamptz");
        b.Property(x => x.DeletionTime).HasColumnType("timestamptz");
        b.Property(x => x.IsDeleted).HasDefaultValue(false);
    }
}
