using System.Text.RegularExpressions;

namespace Rharness.Supervisor.Env;

/// <summary>
/// Версия из вывода команды: первая непустая строка, из неё — первое число с точкой, вместе с хвостом из букв и точек
/// (префиксы «git version », «Python », «v» отбрасываются: «2.53.0.windows.1», «3.12.10», «24.19.0»). Числа нет
/// (wsl печатает имена дистрибутивов) — все строки соединяются через запятую. NUL-символы вычищаются: wsl.exe пишет
/// в UTF-16, а каналы читаются как UTF-8.
/// </summary>
public static partial class VersionParser
{
    public const int MaxLength = 80;

    private const string Separator = ", ";

    [GeneratedRegex(@"\d+(\.\d+)+[\w.\-]*")]
    private static partial Regex Number();

    public static string? Parse(string output)
    {
        var lines = output
            .Replace("\0", string.Empty)
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Length > 0)
            .ToArray();
        if (lines.Length == 0)
        {
            return null;
        }

        var match = Number().Match(lines[0]);
        return Truncate(match.Success ? match.Value : string.Join(Separator, lines));
    }

    private static string Truncate(string text) => text.Length <= MaxLength ? text : text[..MaxLength] + "…";
}
