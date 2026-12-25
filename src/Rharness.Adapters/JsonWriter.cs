using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Rharness.Adapters;

/// <summary>
/// Сборка JSON-строк для stdin харнеса без отражения (отражение выключено на уровне runtime):
/// <see cref="Utf8JsonWriter"/> в буфер → строка. Кириллица остаётся кириллицей.
/// </summary>
public static class HarnessJson
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Одна строка JSON (без BOM и без перевода строки) по телу writer-а. Кириллица остаётся кириллицей:
    /// relaxed-кодировщик, как в канале Protocol (stdio между своими процессами, не HTML).
    /// </summary>
    public static string Build(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            write(writer);
        }

        return Utf8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Пишет элемент как есть (сырой JSON); отсутствующий (Undefined) — как null.</summary>
    public static void WriteRaw(this Utf8JsonWriter writer, JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Undefined)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteRawValue(element.GetRawText());
        }
    }

    /// <summary>Свойство-объект/массив как есть; Undefined — свойство null.</summary>
    public static void WriteRaw(this Utf8JsonWriter writer, string name, JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Undefined)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WritePropertyName(name);
            writer.WriteRawValue(element.GetRawText());
        }
    }
}
