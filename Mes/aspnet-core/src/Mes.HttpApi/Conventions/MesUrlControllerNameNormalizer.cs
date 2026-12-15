using System;
using System.Collections.Generic;
using System.Text;
using Volo.Abp.AspNetCore.Mvc.Conventions;

namespace Mes.Conventions;

/// <summary>
/// 控制器 URL 名称规范化器（API规范.md §1.1 / §8.1：实体段为小写连字符复数）。
/// 将 <c>Material</c> 映射为 <c>materials</c>、<c>ProcessRoute</c> 映射为 <c>process-routes</c>、
/// <c>ProductionLine</c> 映射为 <c>production-lines</c>。
/// </summary>
public static class MesUrlControllerNameNormalizer
{
    /// <summary>供 <c>AbpConventionalControllerOptions.UrlControllerNameNormalizer</c> 使用的入口。</summary>
    public static string Normalize(UrlControllerNameNormalizerContext context)
    {
        return ToPluralKebabCase(context.ControllerName);
    }

    /// <summary>把 PascalCase 控制器名转换为「小写连字符 + 复数」形式。</summary>
    public static string ToPluralKebabCase(string controllerName)
    {
        var words = SplitWords(controllerName);
        if (words.Count == 0)
        {
            return string.Empty;
        }

        words[words.Count - 1] = Pluralize(words[words.Count - 1]);
        return string.Join("-", words).ToLowerInvariant();
    }

    private static List<string> SplitWords(string value)
    {
        var words = new List<string>();
        if (string.IsNullOrWhiteSpace(value))
        {
            return words;
        }

        var current = new StringBuilder();

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];

            if (c is '-' or '_' or ' ')
            {
                Flush(words, current);
                continue;
            }

            if (char.IsUpper(c) && current.Length > 0)
            {
                var previous = value[i - 1];
                var nextIsLower = i + 1 < value.Length && char.IsLower(value[i + 1]);

                // 处理 ABCWord / AbcWord / V2Word 三类边界
                if (char.IsLower(previous) || char.IsDigit(previous) || (char.IsUpper(previous) && nextIsLower))
                {
                    Flush(words, current);
                }
            }

            current.Append(c);
        }

        Flush(words, current);
        return words;
    }

    private static void Flush(List<string> words, StringBuilder current)
    {
        if (current.Length > 0)
        {
            words.Add(current.ToString());
            current.Clear();
        }
    }

    /// <summary>英文名词复数化（仅覆盖控制器名场景：material / warehouse / process-route 等）。</summary>
    public static string Pluralize(string word)
    {
        if (string.IsNullOrEmpty(word))
        {
            return word;
        }

        var lower = word.ToLowerInvariant();

        if (lower.EndsWith("s", StringComparison.Ordinal)
            || lower.EndsWith("x", StringComparison.Ordinal)
            || lower.EndsWith("z", StringComparison.Ordinal)
            || lower.EndsWith("ch", StringComparison.Ordinal)
            || lower.EndsWith("sh", StringComparison.Ordinal))
        {
            return word + "es";
        }

        if (lower.EndsWith("y", StringComparison.Ordinal) && lower.Length > 1 && !IsVowel(lower[lower.Length - 2]))
        {
            return word.Substring(0, word.Length - 1) + "ies";
        }

        return word + "s";
    }

    private static bool IsVowel(char c)
    {
        return c is 'a' or 'e' or 'i' or 'o' or 'u';
    }
}
