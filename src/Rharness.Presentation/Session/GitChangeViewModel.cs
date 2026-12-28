using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Строка Changes / Staged Changes панели «Git» (features 3.6, как в VS Code): буква состояния (U M A D R C ! UU —
/// <see cref="Letter"/>), путь, старый путь для переименования/копии. Файл с правками в индексе и на диске —
/// две строки, как в списках VS Code. Клик — дифф этого файла (<see cref="GitViewModel.OpenChange"/>).
/// </summary>
public sealed class GitChangeViewModel : ViewModelBase
{
    public GitChangeViewModel(FileChange change)
    {
        Path = change.Path;
        Status = change.Status;
        Staged = change.Staged;
        OldPath = change.OldPath;
    }

    public string Path { get; }

    public FileStatus Status { get; }

    public bool Staged { get; }

    public string? OldPath { get; }

    /// <summary>Буква как в VS Code: untracked — U, modified — M, added — A, deleted — D, renamed — R, copied — C, конфликт — UU, ignored — !.</summary>
    public string Letter => Status switch
    {
        FileStatus.Untracked => "U",
        FileStatus.Modified => "M",
        FileStatus.Added => "A",
        FileStatus.Deleted => "D",
        FileStatus.Renamed => "R",
        FileStatus.Copied => "C",
        FileStatus.Unmerged => "UU",
        FileStatus.Ignored => "!",
        _ => "?",
    };

    /// <summary>Имя без каталога; для переименования — «старое → новое».</summary>
    public string Name
    {
        get
        {
            var name = System.IO.Path.GetFileName(Path);
            return Status is FileStatus.Renamed or FileStatus.Copied && OldPath is { } old ? System.IO.Path.GetFileName(old) + " → " + name : name;
        }
    }

    /// <summary>По-русски для подсказки: «изменён», «новый», «удалён», «переименован», «конфликт».</summary>
    public string StatusText => Status switch
    {
        FileStatus.Untracked => "новый, не в индексе",
        FileStatus.Modified => "изменён",
        FileStatus.Added => "добавлен",
        FileStatus.Deleted => "удалён",
        FileStatus.Renamed => "переименован",
        FileStatus.Copied => "скопирован",
        FileStatus.Unmerged => "конфликт",
        FileStatus.Ignored => "игнорируется",
        _ => Status.ToString(),
    } + (Staged ? " · в индексе" : string.Empty);

    /// <summary>Цвет буквы: новое/добавленное — зелёный, удалённое — красный, изменённое — янтарный, конфликт — красный.</summary>
    public GitChangeTone Tone => Status switch
    {
        FileStatus.Untracked or FileStatus.Added or FileStatus.Copied => GitChangeTone.Added,
        FileStatus.Deleted or FileStatus.Unmerged => GitChangeTone.Deleted,
        FileStatus.Renamed or FileStatus.Modified => GitChangeTone.Modified,
        _ => GitChangeTone.Neutral,
    };
}

public enum GitChangeTone { Neutral, Modified, Added, Deleted }
