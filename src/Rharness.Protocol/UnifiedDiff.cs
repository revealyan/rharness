namespace Rharness.Protocol;

/// <summary>
/// Разбор unified diff — текста патча git (<c>git/diff</c>, <c>git show</c>) или строки <c>diff</c> события <c>fileEdit</c>
/// (адаптер собирает её из «старый текст → новый текст») — в <see cref="FileDiff"/>. Один DTO на оба источника:
/// виджет диффа оболочки строит модель одним кодом. Понимает заголовки <c>diff --git</c> (в том числе без хунков —
/// переименование со 100 % сходством), <c>Binary files … differ</c>, <c>@@ -a[,b] +c[,d] @@</c> без счётчика при единственной
/// строке, маркер «нет перевода строки в конце». Строки вне файлов и хунков игнорируются.
/// </summary>
public static partial class UnifiedDiff
{
    /// <summary>Текст маркера <c>\ No newline at end of file</c> без обратной косой черты — им заполняется <see cref="DiffLine.Text"/>.</summary>
    public const string NoNewlineMarker = "No newline at end of file";

    /// <summary>Патч целиком: файлы по порядку и суммы ± по всем хункам.</summary>
    public static GitDiffResult Parse(string patch)
    {
        var files = new List<FileDiff>();
        var add = 0;
        var del = 0;
        FileBuilder? file = null;
        HunkBuilder? hunk = null;
        var lines = patch.Length == 0 ? [] : patch.Replace("\r\n", "\n").Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            // заголовок файла: «---» узнаём по следующей «+++» — иначе удалённая строка «-- x» выглядела бы как заголовок
            if (line.StartsWith("--- ", StringComparison.Ordinal) && i + 1 < lines.Length && lines[i + 1].StartsWith("+++ ", StringComparison.Ordinal))
            {
                hunk?.Flush();
                hunk = null;
                // после «diff --git» (и его расширенных заголовков rename/index) «---» относится к тому же файлу;
                // новый — если текущий уже имеет свой «---/+++»
                if (file is null || file.HasPatchHeader)
                {
                    file = StartFile(files, file);
                }

                file.OldPath = Path(line);
                file.HasPatchHeader = true;
                continue;
            }

            if (line.StartsWith("+++ ", StringComparison.Ordinal) && file is { NewPath: null } && hunk is null)
            {
                file.NewPath = Path(line);
                continue;
            }

            if (line.StartsWith("@@ -", StringComparison.Ordinal) && file is not null)
            {
                hunk?.Flush();
                hunk = file.AddHunk(line);
                continue;
            }

            if (hunk is not null && hunk.TryAdd(line, out var diffLine))
            {
                if (diffLine.Kind == DiffLineKind.Add)
                {
                    add++;
                }
                else if (diffLine.Kind == DiffLineKind.Del)
                {
                    del++;
                }

                continue;
            }

            hunk = null; // TryAdd при отказе сбросил хунок сам
            file = Header(line, file, files);
        }

        hunk?.Flush();
        StartFile(files, file); // последний файл
        return new GitDiffResult(files.ToArray(), add, del);
    }

    /// <summary>Заголовки без хунков: <c>diff --git</c>, <c>rename/copy from/to</c>, <c>Binary files …</c> — текущий файл или новый.</summary>
    private static FileBuilder? Header(string line, FileBuilder? file, List<FileDiff> files)
    {
        if (line.StartsWith("diff --git ", StringComparison.Ordinal))
        {
            file = StartFile(files, file);
            file.GitHeader = line;
        }
        else if (line.StartsWith("rename from ", StringComparison.Ordinal) || line.StartsWith("copy from ", StringComparison.Ordinal))
        {
            file ??= new FileBuilder();
            file.OldPath = line[12..];
        }
        else if (line.StartsWith("rename to ", StringComparison.Ordinal) || line.StartsWith("copy to ", StringComparison.Ordinal))
        {
            file ??= new FileBuilder();
            file.NewPath = line[10..];
        }
        else if (line.StartsWith("Binary files ", StringComparison.Ordinal) || line.StartsWith("GIT binary patch", StringComparison.Ordinal))
        {
            file ??= new FileBuilder();
            file.Binary = true;
        }

        return file;
    }

    /// <summary><c>a/path</c>, <c>b/path</c>, <c>/dev/null</c> → <c>path</c>, null; обрезает кавычки и метку времени после табуляции.</summary>
    private static string? Path(string header)
    {
        var path = header[4..];
        var tab = path.IndexOf('\t');
        if (tab >= 0)
        {
            path = path[..tab];
        }

        path = path.Trim();
        if (path == "/dev/null")
        {
            return null;
        }

        var slash = path.IndexOf('/');
        var rest = slash < 0 ? "" : path[(slash + 1)..];
        var unprefixed = slash >= 0 && path[..slash] is "a" or "b" && rest.Length > 0 ? rest : path;
        return unprefixed.Length >= 2 && unprefixed[0] == '"' && unprefixed[^1] == '"' ? unprefixed[1..^1] : unprefixed;
    }

    /// <summary>Закрывает текущий файл (если в нём было хоть что-то) и начинает новый.</summary>
    private static FileBuilder StartFile(List<FileDiff> files, FileBuilder? current)
    {
        if (current is { HasContent: true })
        {
            files.Add(current.Build());
        }

        return new FileBuilder();
    }

    private sealed class FileBuilder
    {
        private readonly List<DiffHunk> _hunks = [];

        public string? OldPath { get; set; }

        public string? NewPath { get; set; }

        public bool Binary { get; set; }

        /// <summary><c>diff --git a/x b/y</c> — запасной источник путей, когда строк <c>---/+++</c> нет (смена режима).</summary>
        public string? GitHeader { get; set; }

        public bool HasContent => HasPatchHeader || OldPath is not null || NewPath is not null || Binary || _hunks.Count > 0 || GitHeader is not null;

        /// <summary>У файла уже был свой <c>--- …</c> — следующий относится уже к новому файлу.</summary>
        public bool HasPatchHeader { get; set; }

        public HunkBuilder AddHunk(string header) => HunkBuilder.Start(header, _hunks);

        public FileDiff Build()
        {
            var (old, @new) = (OldPath, NewPath);
            if (old is null && @new is null && GitHeader is { } header)
            {
                // a/x b/x — пути совпадают, иначе делим по последнему « b/»
                var body = header[11..];
                var split = body.EndsWith("b/" + body[2..], StringComparison.Ordinal) ? body.Length / 2 : body.LastIndexOf(" b/", StringComparison.Ordinal);
                if (body.StartsWith("a/", StringComparison.Ordinal) && split > 2)
                {
                    (old, @new) = (body[2..split], body[(split + 3)..]);
                }
            }

            return new FileDiff(old, @new, Binary, [.. _hunks]);
        }
    }
}
