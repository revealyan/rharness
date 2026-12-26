using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Sessions;

namespace Rharness.Supervisor.Storage;

/// <summary>
/// Сводка чужой сессии по голове и хвосту её файла: id, проект, имя, время, счётчик сообщений, версия, ветка, модель.
/// Путь проекта — из <c>cwd</c> записей; slug каталога — запас (декодирование неоднозначно). Имя —
/// <c>custom-title</c> › <c>ai-title</c> › <c>summary</c> › первая реплика человека (обрезана как наше имя из промпта).
/// </summary>
public static class ClaudeNativeSummary
{
    public static ForeignSessionInfo Build(string path, IReadOnlyList<NativeRecord> head, IReadOnlyList<NativeRecord> tail)
    {
        var all = Merge(head, tail);
        var directory = new DirectoryInfo(path).Parent!;
        var file = new FileInfo(path);
        var nativeId = all.Select(r => r.SessionId).FirstOrDefault(s => !string.IsNullOrEmpty(s))
            ?? Path.GetFileNameWithoutExtension(path);
        var startedAt = Stamps(all).FirstOrDefault() ?? file.CreationTimeUtc; // у title-записей timestamp нет — берём первый/последний непустой
        var lastAt = Stamps(all).LastOrDefault() ?? file.LastWriteTimeUtc;
        var sampled = tail.Count > 0;

        return new ForeignSessionInfo(
            nativeId!,
            all.Select(r => r.Cwd).FirstOrDefault(c => !string.IsNullOrEmpty(c)) ?? ClaudeNativeSessions.SlugToPath(directory.Name),
            all.Where(r => r.Type == NativeRecord.CustomTitle).Select(r => r.Title).LastOrDefault()
                ?? all.Where(r => r.Type == NativeRecord.AiTitle).Select(r => r.Title).LastOrDefault()
                ?? all.Where(r => r.Type == NativeRecord.Summary).Select(r => r.Title).LastOrDefault()
                ?? SessionTitles.FromPrompt(all.FirstOrDefault(r => r.IsHumanMessage)?.HumanText),
            startedAt.Kind == DateTimeKind.Utc ? startedAt : startedAt.ToUniversalTime(),
            lastAt.Kind == DateTimeKind.Utc ? lastAt : lastAt.ToUniversalTime(),
            all.Count(r => r.IsDialog),
            all.Where(r => r.Version is not null).Select(r => r.Version).LastOrDefault(),
            all.Where(r => r.GitBranch is not null).Select(r => r.GitBranch).LastOrDefault(),
            all.Length > 0 && all.All(r => r.IsSidechain),
            ParentOf(path),
            Model: all.Where(r => r.Type == NativeRecord.Assistant && r.Message?.Model is not null).Select(r => r.Message!.Model).LastOrDefault(),
            SizeBytes: file.Length,
            Sampled: sampled);
    }

    private static IEnumerable<DateTime?> Stamps(NativeRecord[] all) => all.Select(r => r.Timestamp).Where(t => t is not null);

    /// <summary>Голова + хвост без дублей (у короткого файла они перекрываются) — по <c>uuid</c>, без него — каждая запись уникальна.</summary>
    private static NativeRecord[] Merge(IReadOnlyList<NativeRecord> head, IReadOnlyList<NativeRecord> tail)
    {
        if (tail.Count == 0)
        {
            return [.. head];
        }

        var seen = head.Where(r => r.Uuid is not null).Select(r => r.Uuid!).ToHashSet(StringComparer.Ordinal);
        return [.. head, .. tail.Where(r => r.Uuid is null || seen.Add(r.Uuid))];
    }

    /// <summary>Родитель сабагента: файл в <c>&lt;родитель&gt;/subagents/…/agent-*.jsonl</c>; у обычного файла null.</summary>
    internal static string? ParentOf(string path)
    {
        var directory = new DirectoryInfo(path).Parent;
        for (var current = directory; current is not null && current.Parent is not null; current = current.Parent)
        {
            if (string.Equals(current.Name, "subagents", StringComparison.OrdinalIgnoreCase))
            {
                return current.Parent.Name;
            }
        }

        return null;
    }
}

/// <summary>
/// Родное хранилище Claude Code (только чтение): <c>~/.claude/projects/&lt;slug&gt;/&lt;id&gt;.jsonl</c> или
/// <c>CLAUDE_CONFIG_DIR/projects</c> — references-2/tasks-and-sessions.md §2, §4. Slug = путь проекта, где <c>C:</c> →
/// <c>C-</c>, разделители → <c>-</c>; декодирование неоднозначно (<c>-</c> в имени каталога неотличим от разделителя),
/// поэтому путь проекта берётся из <c>cwd</c> записей, slug — запас. Вложенные <c>&lt;id&gt;/subagents/*.jsonl</c>
/// (сабагенты) не перечисляются: это не сессии человека.
/// </summary>
public sealed class ClaudeNativeSessions(string root)
{
    public const string HarnessName = "claude";

    public string Root { get; } = root;

    public static ClaudeNativeSessions FromEnvironment(IEnvironmentProvider environment) => new(ResolveRoot(environment));

    /// <summary><c>CLAUDE_CONFIG_DIR/projects</c>, иначе <c>%USERPROFILE%\.claude\projects</c>.</summary>
    public static string ResolveRoot(IEnvironmentProvider environment)
    {
        var config = environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        if (!string.IsNullOrWhiteSpace(config))
        {
            return Path.GetFullPath(Path.Combine(config, "projects"));
        }

        var home = environment.GetEnvironmentVariable("USERPROFILE") ?? environment.GetEnvironmentVariable("HOME") ?? string.Empty;
        return Path.GetFullPath(Path.Combine(home, ".claude", "projects"));
    }

    /// <summary>Все сессии — прямые дети <c>*.jsonl</c> в каталогах-слагах, последние сверху; пустые и нечитаемые файлы пропущены.</summary>
    public IReadOnlyList<ForeignSessionInfo> List()
    {
        if (!Directory.Exists(Root))
        {
            return [];
        }

        List<ForeignSessionInfo> sessions = [];
        foreach (var directory in Directory.EnumerateDirectories(Root))
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*.jsonl", SearchOption.TopDirectoryOnly))
            {
                if (Summarize(file) is { } info)
                {
                    sessions.Add(info);
                }
            }
        }

        return sessions.OrderByDescending(s => s.LastAt).ThenBy(s => s.NativeId, StringComparer.Ordinal).ToArray();
    }

    /// <summary>Файл сессии по её id (имя файла без расширения) — во всех слагах; null — нет. id обязан быть простым именем.</summary>
    public string? FindFile(string? nativeId)
    {
        if (string.IsNullOrEmpty(nativeId) || nativeId != Path.GetFileName(nativeId) || nativeId.Contains("..", StringComparison.Ordinal)
            || nativeId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !Directory.Exists(Root))
        {
            return null;
        }

        foreach (var directory in Directory.EnumerateDirectories(Root))
        {
            var file = Path.Combine(directory, nativeId + ".jsonl");
            if (File.Exists(file))
            {
                return file;
            }
        }

        return null;
    }

    /// <summary>Сводка одной сессии: голова файла, хвост — если файл не кончился; null — пуст или не читается.</summary>
    public ForeignSessionInfo? Summarize(string path)
    {
        try
        {
            var (head, complete) = ClaudeNativeReader.ReadHead(path);
            if (head.Count == 0)
            {
                return null;
            }

            var tail = complete
                ? []
                : ClaudeNativeReader.Tail(path, ClaudeNativeReader.SampleLines).Select(ClaudeNativeRecord.Parse).Where(r => r is not null).Select(r => r!).ToArray();
            return ClaudeNativeSummary.Build(path, head, tail);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null; // файл удалён между листингом и чтением или заперт — не сессия, о котором стоит шуметь
        }
    }

    /// <summary>Файл целиком (для импорта); null — файла нет.</summary>
    public NativeFile? Read(string? nativeId) => FindFile(nativeId) is { } file ? ClaudeNativeReader.Read(file) : null;

    /// <summary>Путь проекта → slug: <c>C:\work\app</c> → <c>C--work-app</c> (диск <c>C:</c> → <c>C-</c>, разделители → <c>-</c>).</summary>
    public static string PathToSlug(string path) => path.Replace(':', '-').Replace('\\', '-').Replace('/', '-');

    /// <summary>Slug → путь проекта, приблизительно: <c>C--work-app</c> → <c>C:\work\app</c>; без диска — <c>-home-user</c> → <c>/home/user</c>.</summary>
    public static string SlugToPath(string slug)
    {
        if (slug.Length >= 3 && char.IsAsciiLetter(slug[0]) && slug[1] == '-' && slug[2] == '-')
        {
            return char.ToUpperInvariant(slug[0]) + ":\\" + slug[3..].Replace('-', '\\');
        }

        return "/" + slug.TrimStart('-').Replace('-', '/');
    }
}
