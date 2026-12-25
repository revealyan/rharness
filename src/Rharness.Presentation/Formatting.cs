using System.Globalization;

namespace Rharness.Presentation;

/// <summary>Строки для UI: длительности, размеры, токены, проценты, русское множественное число — в одном месте, чтобы писать одинаково.</summary>
public static class Formatting
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    /// <summary>Форма слова по числу: 1 шаг · 2 шага · 5 шагов (11–14 — много).</summary>
    public static string Plural(int count, string one, string few, string many)
    {
        var mod10 = count % 10;
        var mod100 = count % 100;
        if (mod10 == 1 && mod100 != 11)
        {
            return one;
        }

        return mod10 is >= 2 and <= 4 && mod100 is not >= 12 and <= 14 ? few : many;
    }

    /// <summary>Число с словом в правильной форме: <c>Count(3, "шаг", "шага", "шагов")</c> → «3 шага».</summary>
    public static string Count(int count, string one, string few, string many) =>
        $"{count} {Plural(count, one, few, many)}";

    /// <summary>Длительность: «800 мс», «8 с», «1 мин 20 с», «1 ч 5 мин».</summary>
    public static string Duration(int milliseconds)
    {
        var span = TimeSpan.FromMilliseconds(milliseconds);
        if (span.TotalSeconds < 1)
        {
            return $"{milliseconds} мс";
        }

        if (span.TotalSeconds < 60)
        {
            return $"{(int)span.TotalSeconds} с";
        }

        var minutes = (int)span.TotalMinutes;
        if (minutes < 60)
        {
            return span.Seconds == 0 ? $"{minutes} мин" : $"{minutes} мин {span.Seconds} с";
        }

        var rest = minutes % 60;
        return rest == 0 ? $"{(int)span.TotalHours} ч" : $"{(int)span.TotalHours} ч {rest} мин";
    }

    /// <summary>Размер: «512 КБ», «12 МБ», «1,5 ГБ»; null — пустая строка.</summary>
    public static string Bytes(long? bytes)
    {
        if (bytes is null)
        {
            return string.Empty;
        }

        double value = bytes.Value;
        string[] units = ["Б", "КБ", "МБ", "ГБ"];
        for (var unit = 0; unit < units.Length - 1 && value >= 1024; unit++)
        {
            value /= 1024;
            if (value < 1024)
            {
                var digits = value < 10 ? "0.#" : "0";
                return string.Format(Russian, $"{{0:{digits}}} {{1}}", value, units[unit + 1]);
            }
        }

        return string.Format(Russian, "{0:0.#} ГБ", value);
    }

    /// <summary>Проценты: null (неизвестно) — пустая строка.</summary>
    public static string Percent(double? fraction) =>
        fraction is { } f ? string.Format(Russian, "{0:0}%", Math.Clamp(fraction * 100, 0, 100)) : string.Empty;

    /// <summary>Токены с разрядами: «19 540».</summary>
    public static string Tokens(int count) => string.Format(Russian, "{0:N0}", count);

    /// <summary>Время суток в локальной зоне: «14:05».</summary>
    public static string Time(DateTime at) => at.ToLocalTime().ToString("HH:mm", Russian);
}
