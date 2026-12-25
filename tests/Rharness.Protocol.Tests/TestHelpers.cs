using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Rharness.Protocol.Tests;

/// <summary>Общий цикл проверки контракта: пример из спецификации → десериализация → сериализация → эквивалентный JSON.</summary>
internal static class Json
{
    public static JsonNode Parse(string json) => JsonNode.Parse(json)!;

    /// <summary>Эквивалентность по <see cref="JsonNode.DeepEquals"/>: порядок свойств и формат чисел не важны, важны значения.</summary>
    public static void AssertEquivalent(string expected, string actual) =>
        Assert.True(JsonNode.DeepEquals(Parse(expected), Parse(actual)), $"ожидалось:{Environment.NewLine}{expected}{Environment.NewLine}получено:{Environment.NewLine}{actual}");

    /// <summary>JSON → T → JSON через контекст канала (без отражения); возвращает сериализованный текст.</summary>
    public static string Roundtrip<T>(string json, JsonTypeInfo<T> typeInfo)
    {
        var value = JsonSerializer.Deserialize(json, typeInfo);
        Assert.NotNull(value);
        return JsonSerializer.Serialize(value, typeInfo);
    }

    /// <summary>JSON → T → JSON, результат эквивалентен исходнику.</summary>
    public static void RoundtripIsEquivalent<T>(string json, JsonTypeInfo<T> typeInfo) =>
        AssertEquivalent(json, Roundtrip(json, typeInfo));
}
