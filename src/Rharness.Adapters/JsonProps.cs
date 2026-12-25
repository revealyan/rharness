using System.Text.Json;

namespace Rharness.Adapters;

/// <summary>
/// Чтение полей сырого JSON харнеса: отсутствие поля, null и неверный тип дают null (или пустой список) —
/// маппер не тонет в TryGetProperty. Расширения — на <see cref="JsonElement"/>, который может быть
/// <see cref="JsonValueKind.Undefined"/> (поле не пришло).
/// </summary>
public static class JsonProps
{
    /// <summary>Поле-объект или поле любого типа, кроме null; null, если поля нет.</summary>
    public static JsonElement? Get(this JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value
            : null;

    public static string? String(this JsonElement obj, string name)
    {
        var value = obj.Get(name);
        return value is { ValueKind: JsonValueKind.String } s ? s.GetString() : null;
    }

    public static int? Int(this JsonElement obj, string name)
    {
        var value = obj.Get(name);
        return value is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var number) ? number : null;
    }

    public static bool? Bool(this JsonElement obj, string name)
    {
        var value = obj.Get(name);
        return value is { ValueKind: JsonValueKind.True or JsonValueKind.False } b ? b.GetBoolean() : null;
    }

    /// <summary>Элементы поля-массива; пусто, если поля нет или это не массив.</summary>
    public static IEnumerable<JsonElement> Items(this JsonElement obj, string name)
    {
        var value = obj.Get(name);
        return value is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray() : [];
    }

    /// <summary>Текст содержимого блока: строка целиком или склейка текстовых блоков массива.</summary>
    public static string ContentText(this JsonElement content) => content.ValueKind switch
    {
        JsonValueKind.String => content.GetString() ?? string.Empty,
        JsonValueKind.Array => string.Join("\n", content.EnumerateArray()
            .Where(b => b.String("type") == "text")
            .Select(b => b.String("text"))
            .Where(t => t is not null)),
        _ => string.Empty,
    };
}
