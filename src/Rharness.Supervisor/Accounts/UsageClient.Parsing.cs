using System.Globalization;
using System.Text.Json;

namespace Rharness.Supervisor.Accounts;

/// <summary>Разбор ответов провайдеров (формат — docs/references-2/limits.md, Z.ai сверен с живым ответом 2026-12-26).</summary>
public sealed partial class UsageClient
{
    /// <summary>5-часовое окно — <c>unit 3</c> (час) × <c>number 5</c>; недельное — <c>unit 6</c> (неделя).</summary>
    public const int HourUnit = 3;

    public const int WeekUnit = 6;

    public const int FiveHours = 5;

    /// <summary>
    /// Z.ai: <c>{"code":200,"data":{"limits":[{"type":"CREDIT_LIMIT","unit":3,"number":5,"usage":28000,"currentValue":4596,
    /// "percentage":16,"nextResetTime":1798289070108}, …]}}</c> — <c>usage</c> лимит, <c>currentValue</c> израсходовано,
    /// наша цифра <c>100·currentValue/usage</c>, <c>percentage</c> их (округлён вниз) — в <see cref="PlanUsageWindow.Utilization"/>,
    /// <c>nextResetTime</c> — epoch мс. Окно узнаём по <c>unit</c>×<c>number</c>, не по <c>type</c> (был TOKENS_LIMIT, стал CREDIT_LIMIT).
    /// </summary>
    public static PlanUsage ParseZai(string json, DateTimeOffset at)
    {
        using var document = JsonDocument.Parse(json);
        var root = Object(document.RootElement);
        var data = ObjectProperty(root, "data") ?? root;
        if (ObjectProperty(data, "limits") is not { ValueKind: JsonValueKind.Array } limits)
        {
            throw new InvalidDataException("В ответе Z.ai нет limits[].");
        }

        PlanUsageWindow? five = null, weekly = null;
        foreach (var limit in limits.EnumerateArray())
        {
            if (!Number(limit, "unit", out var unit) || !Number(limit, "number", out var number) || Window(limit) is not { } window)
            {
                continue;
            }

            if (unit == HourUnit && number == FiveHours)
            {
                five ??= window;
            }
            else if (unit == WeekUnit)
            {
                weekly ??= window;
            }
        }

        return new PlanUsage(five, weekly, UsageProvider.Zai, at);
    }

    /// <summary>Claude: <c>{"five_hour":{"utilization":33.0,"resets_at":"2026-04-11T07:00:00.528743+00:00"},"seven_day":{…}}</c> — <c>utilization</c> уже проценты; окно может быть null.</summary>
    public static PlanUsage ParseOAuth(string json, DateTimeOffset at)
    {
        using var document = JsonDocument.Parse(json);
        var root = Object(document.RootElement);
        return new PlanUsage(OAuthWindow(root, "five_hour"), OAuthWindow(root, "seven_day"), UsageProvider.Oauth, at);
    }

    private static PlanUsageWindow? OAuthWindow(JsonElement root, string name)
    {
        if (ObjectProperty(root, name) is not { } window || !Number(window, "utilization", out var pct))
        {
            return null;
        }

        DateTime? resets = ObjectProperty(window, "resets_at") is { ValueKind: JsonValueKind.String } text
            && DateTimeOffset.TryParse(text.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
                ? at.UtcDateTime
                : null;
        return new PlanUsageWindow(pct, resets);
    }

    private static PlanUsageWindow? Window(JsonElement limit)
    {
        if (!Number(limit, "usage", out var usage) || !Number(limit, "currentValue", out var used))
        {
            return null;
        }

        var pct = usage > 0 ? Math.Round(100.0 * used / usage, 1) : 0;
        DateTime? resets = Number(limit, "nextResetTime", out var millis) ? DateTimeOffset.FromUnixTimeMilliseconds((long)millis).UtcDateTime : null;
        double? theirs = Number(limit, "percentage", out var percentage) && Math.Abs(percentage - pct) >= 0.5 ? percentage : null;
        return new PlanUsageWindow(pct, resets, theirs);
    }

    private static JsonElement Object(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object ? root : throw new InvalidDataException("Ответ провайдера — не JSON-объект.");

    private static JsonElement? ObjectProperty(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) ? value : null;

    /// <summary>Число из числа или числовой строки; чего нет — false.</summary>
    private static bool Number(JsonElement parent, string name, out double value)
    {
        value = 0;
        if (ObjectProperty(parent, name) is not { } property)
        {
            return false;
        }

        if (property.ValueKind == JsonValueKind.Number)
        {
            value = property.GetDouble();
            return true;
        }

        return property.ValueKind == JsonValueKind.String
            && double.TryParse(property.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
