using System.Globalization;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>Один файл диффа (<see cref="FileDiff"/> из <c>git/diff</c> или <c>git/show</c>): заголовок и ± по хункам; строки рисует DiffView.</summary>
public sealed class GitFileDiffViewModel(FileDiff diff)
{
    public FileDiff Diff { get; } = diff;

    /// <summary>Новый путь; для удалённого — старый.</summary>
    public string Path => Diff.NewPath ?? Diff.OldPath ?? string.Empty;

    public string Name => Path[(Path.LastIndexOf('/') + 1)..];

    public bool IsNew => Diff.OldPath is null;

    public bool IsDeleted => Diff.NewPath is null;

    public bool Renamed => Diff.OldPath is { } old && Diff.NewPath is { } now && old != now;

    public int AddLines => Diff.Hunks.Sum(hunk => hunk.Lines.Count(line => line.Kind == DiffLineKind.Add));

    public int DelLines => Diff.Hunks.Sum(hunk => hunk.Lines.Count(line => line.Kind == DiffLineKind.Del));

    public string Stats => Diff.Binary ? string.Empty : $"+{AddLines} −{DelLines}"; // у бинарного только бейдж

    /// <summary>«новый» · «удалён» · «бинарный» · пусто.</summary>
    public string Badge => IsNew ? "новый" : IsDeleted ? "удалён" : Diff.Binary ? "бинарный" : Renamed ? Diff.OldPath! : string.Empty;
}

/// <summary>Дифф целиком: файлы и суммы ± (тот же DTO, что <c>fileEdit</c> в транскрипте, — вид строит строки одним кодом).</summary>
public sealed class GitDiffViewModel(GitDiffResult result)
{
    public IReadOnlyList<GitFileDiffViewModel> Files { get; } = result.Files.Select(file => new GitFileDiffViewModel(file)).ToArray();

    public int Additions => result.Additions;

    public int Deletions => result.Deletions;

    public bool Truncated { get; } = result.Truncated;

    public bool IsEmpty => Files.Count == 0;

    public string Stats => $"+{Additions} −{Deletions}";
}

/// <summary>
/// Коммит истории (<see cref="CommitInfo"/>): короткий хеш, автор, время, тема, ± и файлы; клик — <c>git/show</c>
/// раскрывает тело (<see cref="Detail"/>) с метаданными и диффом.
/// </summary>
public sealed class GitCommitViewModel : ViewModelBase
{
    public GitCommitViewModel(CommitInfo commit)
    {
        Commit = commit;
    }

    public CommitInfo Commit { get; }

    public string Hash => Commit.Hash;

    public string ShortHash => Commit.ShortHash;

    public string Author => Commit.Author;

    public string Subject => Commit.Subject;

    public string? Body => Commit.Body;

    public bool IsMerge => Commit.Parents.Length > 1;

    /// <summary>«28 дек, 14:05» — дата автора в локальной зоне.</summary>
    public string DateText => Commit.AuthoredAt.ToLocalTime().ToString("d MMM", Formatting.Culture).TrimEnd('.') + ", " + Commit.AuthoredAt.ToLocalTime().ToString("HH:mm", Formatting.Culture); // «27 дек, 13:00» — без точки после месяца

    /// <summary>«+12 −3 · 2 файла».</summary>
    public string Stats => $"+{Commit.Stats.Additions} −{Commit.Stats.Deletions} · {Formatting.Count(Commit.Stats.Files, "файл", "файла", "файлов")}";

    /// <summary>Имя автора без почты («Иван Ivanov»).</summary>
    public string AuthorName
    {
        get
        {
            var lt = Author.LastIndexOf('<');
            return lt > 0 ? Author[..lt].Trim() : Author;
        }
    }

    private bool _isExpanded;

    /// <summary>Выбран в истории — под ним тело (<see cref="Detail"/>).</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    private GitCommitDetailViewModel? _detail;

    /// <summary>Тело коммита после <c>git/show</c>; null — ещё не раскрывали или читаем.</summary>
    public GitCommitDetailViewModel? Detail
    {
        get => _detail;
        set => Set(ref _detail, value);
    }
}

/// <summary>Тело коммита из <c>git/show</c>: полный хеш, родители, текст и дифф к родителю.</summary>
public sealed class GitCommitDetailViewModel(GitShowResult show)
{
    public CommitInfo Commit { get; } = show.Commit;

    public GitDiffViewModel Diff { get; } = new(show.Diff);

    public string Parents => string.Join(" ", Commit.Parents.Select(hash => hash[..Math.Min(7, hash.Length)]));
}
