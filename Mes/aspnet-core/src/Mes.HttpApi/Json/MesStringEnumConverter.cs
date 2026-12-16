using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mes.Json;

/// <summary>
/// API规范.md §8.1 D16：API 枚举序列化契约。
/// <para>
/// 输出：枚举一律序列化为枚举名（如 <c>"RawMaterial"</c>），而非数字序号。
/// </para>
/// <para>
/// 输入：同时接受枚举名（大小写不敏感，如 "RawMaterial" / "rawmaterial"）与已定义的整数序号（0 / 1 / 2），
/// 以保持对旧调用方的向后兼容；未定义的整数序号（如 99）与未知枚举名一律拒绝，
/// 避免非法值经 <c>HasConversion&lt;string&gt;</c> 以 "99" 形式污染库内数据。
/// </para>
/// </summary>
public sealed class MesStringEnumConverter : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert)
    {
        // 只声明具体枚举类型：Nullable&lt;TEnum&gt; 由框架的 NullableConverter 自动包装，
        // 若在此处一并声明会导致 CreateConverter 返回非 Nullable 的转换器而类型不匹配。
        return typeToConvert.IsEnum;
    }

    public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        var converterType = typeof(EnumValueConverter<>).MakeGenericType(typeToConvert);
        return (JsonConverter?)Activator.CreateInstance(converterType);
    }

    private sealed class EnumValueConverter<TEnum> : JsonConverter<TEnum>
        where TEnum : struct, Enum
    {
        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.String:
                {
                    var raw = reader.GetString();

                    foreach (var name in Enum.GetNames<TEnum>())
                    {
                        if (string.Equals(name, raw, StringComparison.OrdinalIgnoreCase))
                        {
                            return Enum.Parse<TEnum>(name);
                        }
                    }

                    throw new JsonException(BuildInvalidValueMessage(enumType: typeof(TEnum), actual: raw));
                }

                case JsonTokenType.Number:
                {
                    if (!reader.TryGetInt64(out var number))
                    {
                        throw new JsonException(BuildInvalidValueMessage(typeof(TEnum), "<非整数>"));
                    }

                    var underlyingType = Enum.GetUnderlyingType(typeof(TEnum));

                    object? numericValue;
                    try
                    {
                        numericValue = Convert.ChangeType(number, underlyingType, CultureInfo.InvariantCulture);
                    }
                    catch (Exception exception) when (exception is OverflowException or InvalidCastException)
                    {
                        throw new JsonException(BuildInvalidValueMessage(typeof(TEnum), number.ToString(CultureInfo.InvariantCulture)));
                    }

                    if (numericValue is null || !Enum.IsDefined(typeof(TEnum), numericValue))
                    {
                        throw new JsonException(BuildInvalidValueMessage(typeof(TEnum), number.ToString(CultureInfo.InvariantCulture)));
                    }

                    return (TEnum)Enum.ToObject(typeof(TEnum), numericValue);
                }

                default:
                    throw new JsonException(BuildInvalidValueMessage(typeof(TEnum), reader.TokenType.ToString()));
            }
        }

        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
        {
            // 已定义值输出枚举名；库里遗留的未定义值（历史脏数据）按其数字文本输出，保证读写前后可辨识。
            var name = value.ToString();
            writer.WriteStringValue(name);
        }

        private static string BuildInvalidValueMessage(Type enumType, string? actual)
        {
            var names = Enum.GetNames(enumType);
            var numbers = Enum.GetValues(enumType)
                .Cast<object>()
                .Select(item => Convert.ToInt64(item, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture))
                .ToArray();

            return $"{enumType.Name} 取值非法：实际传入 \"{actual}\"，仅接受枚举名（{string.Join("、", names)}）"
                   + $"或已定义的整数序号（{string.Join("、", numbers)}）。";
        }
    }
}
