using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>
/// Время на проводе — ISO-8601 UTC с фиксированными тремя цифрами миллисекунд, как в спецификации
/// (<c>2026-12-21T14:00:00.123Z</c>). Стандартный конвертер DateTime пишет доли секунд без хвостовых нулей
/// (<c>…08.500Z</c> → <c>…08.5Z</c>, <c>…00.000Z</c> → без долей) — момент тот же, текст другой.
/// Читает любой ISO-8601; при записи Local приводится к UTC.
/// </summary>
internal sealed class TimestampConverter : JsonConverter<DateTime>
{
    private const string Format = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    // Только DateTime: Nullable<DateTime> библиотека оборачивает сама вокруг этого конвертера.
    public override bool CanConvert(Type typeToConvert) => typeToConvert == typeof(DateTime);

    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDateTime();

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value;
        writer.WriteStringValue(utc.ToString(Format, CultureInfo.InvariantCulture));
    }
}
