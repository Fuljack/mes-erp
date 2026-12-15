using System;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace Mes.EntityFrameworkCore.Conventions;

/// <summary>
/// 列名命名约定（数据库设计.md §1.1）：C# 侧 PascalCase，数据库列名 snake_case。
/// 仅作用于本模块业务实体（Mes.* 命名空间），保持 ABP 框架表既有列名不变。
/// 在 MesDbContext.ConfigureConventions 中注册后，对全部已映射属性生效。
/// </summary>
public class SnakeCaseNamingConvention : IModelFinalizingConvention
{
    public void ProcessModelFinalizing(
        IConventionModelBuilder modelBuilder,
        IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            if (!IsBusinessEntity(entityType))
            {
                continue;
            }

            foreach (var property in entityType.GetDeclaredProperties())
            {
                // finalizing 阶段模型仍可变，属性实例同时实现 IMutableProperty
                ((IMutableProperty)property).SetColumnName(ToSnakeCase(property.Name));
            }
        }
    }

    private static bool IsBusinessEntity(IConventionEntityType entityType)
    {
        var ns = entityType.ClrType?.Namespace;
        return ns != null && ns.StartsWith("Mes.", StringComparison.Ordinal)
                            && ns != "Mes.EntityFrameworkCore";
    }

    /// <summary>PascalCase → snake_case，连续大写按一个词处理。</summary>
    public static string ToSnakeCase(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var builder = new StringBuilder(name.Length + 8);

        for (var i = 0; i < name.Length; i++)
        {
            var current = name[i];

            if (char.IsUpper(current))
            {
                var hasPrevious = i > 0;
                var previousIsLowerOrDigit = hasPrevious && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]));
                var nextIsLower = i + 1 < name.Length && char.IsLower(name[i + 1]);

                if (hasPrevious && (previousIsLowerOrDigit || nextIsLower))
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(current));
            }
            else
            {
                builder.Append(current);
            }
        }

        return builder.ToString();
    }
}
