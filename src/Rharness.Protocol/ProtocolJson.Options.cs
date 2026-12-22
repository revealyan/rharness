using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>
/// Контекст для канала — тот единственный, которым пользуются обе стороны. Сгенерированный <see cref="Default"/>
/// тем же хорош во всём, кроме двух вещей, которые атрибут source-gen не выражает: кодировщик и регистр имён enum.
/// Поэтому собираем свой экземпляр с теми же настройками плюс они; опции контекста после создания менять нельзя.
/// </summary>
public sealed partial class ProtocolJson
{
    /// <summary>
    /// ? решение дочки: <see cref="JsonSerializerOptions.Encoder"/> = <see cref="JavaScriptEncoder.UnsafeRelaxedJsonEscaping"/> —
    /// кириллица в канале остаётся читаемой («Привет», а не цепочка \uXXXX). Канал — stdio между своими процессами,
    /// не HTML, так что расслабленное экранирование безопасно.
    /// ? решение дочки: enum — строки camelCase (<c>"oauth"</c>, <c>"acceptEdits"</c>): <c>UseStringEnumConverter</c>
    /// в атрибуте даёт только PascalCase (<c>"AcceptEdits"</c>), политику имён он не применяет — поэтому
    /// <see cref="JsonStringEnumConverter"/> в конвертерах опций (сгенерированный код берёт его первым) с
    /// <see cref="EnumNamingPolicy"/>: обычный CamelCase превратил бы <c>OAuth</c> в <c>"oAuth"</c>.
    /// ? решение дочки: время — <see cref="TimestampConverter"/>: фиксированные миллисекунды <c>.123Z</c>, как в примерах
    /// спецификации (стандартный конвертер пишет <c>.5Z</c> и отбрасывает <c>.000Z</c>).
    /// Остальные настройки повторяют атрибут над классом; расхождение ловит тест ProtocolJsonTests.
    /// </summary>
    public static ProtocolJson Wire { get; } = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(new EnumNamingPolicy()), new TimestampConverter() },
    });
}
