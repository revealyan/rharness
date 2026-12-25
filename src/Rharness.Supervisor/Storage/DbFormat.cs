using System.Globalization;
using Rharness.Protocol;

namespace Rharness.Supervisor.Storage;

/// <summary>
/// Как лежат время и перечисления в базе: время — ISO-8601 UTC с миллисекундами (сортируется как строка, тот же
/// вид, что на проводе), перечисления — camelCase строкой, как в протоколе (<c>acceptEdits</c>, <c>processExited</c>).
/// </summary>
internal static class DbFormat
{
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    public static string Time(DateTime value) =>
        (value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value).ToString(TimeFormat, CultureInfo.InvariantCulture);

    public static DateTime Time(string value) => DateTime.ParseExact(
        value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    /// <summary>Имя enum camelCase: <c>AcceptEdits</c> → <c>acceptEdits</c> (<c>OAuth</c> тоже даёт <c>oAuth</c> — таких значений здесь нет).</summary>
    public static string Name<T>(T value)
        where T : struct, Enum
    {
        var name = value.ToString();
        return name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
    }

    public static T Parse<T>(string value)
        where T : struct, Enum => Enum.Parse<T>(value, ignoreCase: true);
}
