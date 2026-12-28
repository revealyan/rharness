using Rharness.Client;

namespace Rharness.Presentation.Session;

/// <summary>Состояние панели «Git»: ветка, upstream, ahead/behind, ошибки репозитория (-32021 / -32020), «чисто».</summary>
public sealed partial class GitViewModel
{
    private string _branch = string.Empty;
    private string? _upstream;
    private int _ahead;
    private int _behind;
    private string _notice = string.Empty;
    private bool _notRepository;
    private bool _gitNotFound;
    private string _historyError = string.Empty;

    /// <summary>Ветка (<c>HEAD</c> при отделённом HEAD).</summary>
    public string Branch
    {
        get => _branch;
        private set
        {
            if (Set(ref _branch, value))
            {
                OnPropertyChanged(nameof(IsReady));
            }
        }
    }

    public string? Upstream
    {
        get => _upstream;
        private set
        {
            if (Set(ref _upstream, value))
            {
                OnPropertyChanged(nameof(HasUpstream));
                OnPropertyChanged(nameof(UpstreamShort));
            }
        }
    }

    /// <summary>Upstream задан — показываем его имя.</summary>
    public bool HasUpstream => Upstream is not null;

    /// <summary>«origin/main» без префикса <c>origin/</c> — короче в шапке; пусто — upstream нет.</summary>
    public string UpstreamShort => Upstream is null ? string.Empty : Upstream.Contains('/') ? Upstream[(Upstream.IndexOf('/') + 1)..] : Upstream;

    public int Ahead
    {
        get => _ahead;
        private set
        {
            if (Set(ref _ahead, value))
            {
                OnPropertyChanged(nameof(DivergenceText));
            }
        }
    }

    public int Behind
    {
        get => _behind;
        private set
        {
            if (Set(ref _behind, value))
            {
                OnPropertyChanged(nameof(DivergenceText));
            }
        }
    }

    /// <summary>«↑1 ↓2» относительно upstream (по последнему fetch); пусто — в синкроне или upstream нет.</summary>
    public string DivergenceText => Ahead == 0 && Behind == 0 ? string.Empty : $"↑{Ahead} ↓{Behind}";

    /// <summary>«Это не репозиторий» · «git не найден — установите Git» · текст прочей ошибки · «Папка проекта не выбрана».</summary>
    public string Notice
    {
        get => _notice;
        private set => Set(ref _notice, value);
    }

    /// <summary>Папка не в репозитории (-32021): панель притушена, списки пустые.</summary>
    public bool NotRepository
    {
        get => _notRepository;
        private set
        {
            if (Set(ref _notRepository, value))
            {
                OnPropertyChanged(nameof(IsReady));
            }
        }
    }

    /// <summary>git не найден (-32020): «установите Git».</summary>
    public bool GitNotFound
    {
        get => _gitNotFound;
        private set
        {
            if (Set(ref _gitNotFound, value))
            {
                OnPropertyChanged(nameof(IsReady));
            }
        }
    }

    /// <summary>Репозиторий найден и git есть: статус прочитан (есть ветка), без ошибок «не репозиторий»/«git не найден».</summary>
    public bool IsReady => Branch.Length > 0 && !NotRepository && !GitNotFound;

    public string HistoryError
    {
        get => _historyError;
        private set => Set(ref _historyError, value);
    }

    /// <summary>Ни Changes, ни Staged — «Чисто».</summary>
    public bool IsClean => Changes.Count == 0 && Staged.Count == 0;

    /// <summary>Изменения служебных файлов, по которым статус устарел: индекс, HEAD, ссылки.</summary>
    private static bool IsGitInternal(string path) =>
        path.StartsWith(".git/index", StringComparison.Ordinal) || path.StartsWith(".git/HEAD", StringComparison.Ordinal) || path.StartsWith(".git/refs", StringComparison.Ordinal);
}
