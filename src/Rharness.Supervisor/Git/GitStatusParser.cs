using Rharness.Protocol;

namespace Rharness.Supervisor.Git;

/// <summary>
/// Разбор <c>git status --porcelain=v1 -z -b</c>: первая запись — <c>## ветка...upstream [ahead N, behind M]</c>, дальше
/// по записи <c>XY путь</c> через NUL (для R/C — ещё и старый путь следующей записью). X — индекс (staged), Y — рабочая копия;
/// файл с правками в обеих местах попадает в список дважды. Пути git даёт от корня репозитория — <paramref name="prefix"/>
/// (каталог проекта внутри репозитория, со «/» на конце) отрезается, чужое отбрасывается.
/// </summary>
public static class GitStatusParser
{
    public static GitStatusResult Parse(string output, string prefix = "")
    {
        var tokens = output.Split('\0');
        var changes = new List<FileChange>();
        (var branch, var upstream, var ahead, var behind) = ("HEAD", (string?)null, 0, 0);
        var i = 0;
        if (tokens.Length > 0 && tokens[0].StartsWith("## ", StringComparison.Ordinal))
        {
            (branch, upstream, ahead, behind) = Header(tokens[0][3..]);
            i = 1;
        }

        for (; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (token.Length < 4)
            {
                continue;
            }

            var x = token[0];
            var y = token[1];
            var path = token[3..];
            var oldPath = x is 'R' or 'C' && i + 1 < tokens.Length ? tokens[++i] : null;
            if (prefix.Length > 0)
            {
                if (oldPath is not null && oldPath.StartsWith(prefix, StringComparison.Ordinal))
                {
                    oldPath = oldPath[prefix.Length..];
                }

                if (!path.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                path = path[prefix.Length..];
            }

            if (x == '?' && y == '?')
            {
                changes.Add(new FileChange(path, FileStatus.Untracked, Staged: false, null));
            }
            else if (x == '!' && y == '!')
            {
                changes.Add(new FileChange(path, FileStatus.Ignored, Staged: false, null));
            }
            else if (IsUnmerged(x, y))
            {
                changes.Add(new FileChange(path, FileStatus.Unmerged, Staged: false, null));
            }
            else
            {
                if (x != ' ')
                {
                    changes.Add(new FileChange(path, Status(x), Staged: true, oldPath));
                }

                if (y != ' ')
                {
                    changes.Add(new FileChange(path, Status(y), Staged: false, null));
                }
            }
        }

        return new GitStatusResult(branch, upstream, ahead, behind, [.. changes]);
    }

    /// <summary><c>main...origin/main [ahead 1, behind 2]</c> · <c>main</c> · <c>HEAD (no branch)</c> · <c>No commits yet on fresh</c>.</summary>
    private static (string Branch, string? Upstream, int Ahead, int Behind) Header(string header)
    {
        if (header.StartsWith("HEAD (no branch)", StringComparison.Ordinal))
        {
            return ("HEAD", null, 0, 0);
        }

        const string unborn = "No commits yet on ";
        if (header.StartsWith(unborn, StringComparison.Ordinal))
        {
            return (header[unborn.Length..], null, 0, 0);
        }

        var bracket = header.IndexOf(" [", StringComparison.Ordinal);
        var names = bracket < 0 ? header : header[..bracket];
        var ahead = 0;
        var behind = 0;
        if (bracket >= 0)
        {
            foreach (var part in header[(bracket + 2)..].TrimEnd(']').Split(", "))
            {
                if (part.StartsWith("ahead ", StringComparison.Ordinal))
                {
                    ahead = int.Parse(part[6..], System.Globalization.CultureInfo.InvariantCulture);
                }
                else if (part.StartsWith("behind ", StringComparison.Ordinal))
                {
                    behind = int.Parse(part[7..], System.Globalization.CultureInfo.InvariantCulture);
                }
            }
        }

        var dots = names.IndexOf("...", StringComparison.Ordinal);
        return dots < 0 ? (names, null, ahead, behind) : (names[..dots], names[(dots + 3)..], ahead, behind);
    }

    /// <summary>DD · AU · UD · UA · DU · AA · UU — конфликт (в porcelain U «широкий»: пары с A и D тоже).</summary>
    private static bool IsUnmerged(char x, char y) =>
        x == 'U' || y == 'U' || (x == 'A' && y == 'A') || (x == 'D' && y == 'D');

    private static FileStatus Status(char code) => code switch
    {
        'M' or 'T' => FileStatus.Modified,
        'A' => FileStatus.Added,
        'D' => FileStatus.Deleted,
        'R' => FileStatus.Renamed,
        'C' => FileStatus.Copied,
        _ => FileStatus.Modified,
    };
}
