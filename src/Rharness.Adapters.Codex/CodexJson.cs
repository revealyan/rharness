using System.Text.Json;
using Rharness.Adapters;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Сборка <see cref="JsonElement"/> для аргументов инструментов и апрувов: строка через <see cref="HarnessJson.Build"/>
/// → <see cref="JsonDocument.Parse(ReadOnlySpan{char},JsonDocumentOptions)"/> → клон, переживающий освобождение документа.
/// Без отражения (отражение выключено на уровне runtime).
/// </summary>
internal static class CodexJson
{
    public static JsonElement Element(Action<Utf8JsonWriter> write)
    {
        using var document = JsonDocument.Parse(HarnessJson.Build(write));
        return document.RootElement.Clone();
    }

    /// <summary>Объект из пар (имя, значение-как-есть): отсутствующее (Undefined) поле пропускается.</summary>
    public static JsonElement Input(params (string Name, JsonElement? Value)[] fields) =>
        Element(writer =>
        {
            writer.WriteStartObject();
            foreach (var (name, value) in fields)
            {
                if (value is { ValueKind: not JsonValueKind.Undefined } v)
                {
                    writer.WriteRaw(name, v);
                }
            }

            writer.WriteEndObject();
        });

    /// <summary>Массив строк.</summary>
    public static JsonElement StringArray(params string[] items) =>
        Element(writer =>
        {
            writer.WriteStartArray();
            foreach (var item in items)
            {
                writer.WriteStringValue(item);
            }

            writer.WriteEndArray();
        });
}
