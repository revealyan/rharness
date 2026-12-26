using System.Globalization;
using Rharness.Protocol;

namespace Rharness.Supervisor.Git;

/// <summary>
/// Разбор потока <c>git log --numstat -z --format=…</c> (то же для <c>show</c>): поля коммита через NUL, затем NUL-терминатор
/// git, затем строки numstat <c>+ − путь</c> через NUL (первая начинается с перевода строки; бинарный файл — <c>- - путь</c>;
/// переименование — счётчики с пустым путём и два следующих токена: старый и новый путь). Хеш в начале токена — новый коммит.
/// </summary>
public static class GitLogParser
{
    /// <summary>Поля: hash · short · parents · author name · author date ISO · subject · body.</summary>
    public const string Format = "%H%x00%h%x00%P%x00%an%x00%aI%x00%s%x00%b";

    public static CommitInfo[] Parse(string output)
    {
        var tokens = output.Split('\0');
        var commits = new List<CommitInfo>();
        var i = 0;
        while (i < tokens.Length)
        {
            if (!IsRevision(tokens[i]) || i + 6 >= tokens.Length)
            {
                i++;
                continue;
            }

            var hash = tokens[i];
            var shortHash = tokens[i + 1];
            var parents = tokens[i + 2].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var author = tokens[i + 3];
            var date = DateTimeOffset.Parse(tokens[i + 4], CultureInfo.InvariantCulture).UtcDateTime;
            var subject = tokens[i + 5];
            var body = tokens[i + 6].TrimEnd();
            i += 7;

            var add = 0;
            var del = 0;
            var files = 0;
            while (i < tokens.Length && !IsRevision(tokens[i]))
            {
                var line = tokens[i].TrimStart('\n');
                if (line.Length == 0)
                {
                    i++;
                    continue;
                }

                var tabs = line.Split('\t');
                if (tabs.Length != 3)
                {
                    break; // не numstat — дальше что-то незнакомое, коммит всё равно отдаем
                }

                add += tabs[0] == "-" ? 0 : int.Parse(tabs[0], CultureInfo.InvariantCulture);
                del += tabs[1] == "-" ? 0 : int.Parse(tabs[1], CultureInfo.InvariantCulture);
                files++;
                i += tabs[2].Length == 0 ? 3 : 1; // переименование: старый и новый путь — следующие два токена
            }

            commits.Add(new CommitInfo(hash, shortHash, parents, author, date, subject, body.Length == 0 ? null : body, new CommitStats(add, del, files)));
        }

        return [.. commits];
    }

    /// <summary>Полный (40) или короткий хеш — и ничего другого: с этого токена начинается коммит.</summary>
    public static bool IsRevision(string token) => token.Length is >= 4 and <= 40 && token.All(Uri.IsHexDigit);
}
