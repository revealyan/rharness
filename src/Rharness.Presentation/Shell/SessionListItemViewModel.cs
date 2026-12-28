using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Строка сайдбара «проект › сессии» (features 2.4, 2.6, 2.10, 2.12): имя, харнес, статус, время, «нужно внимание» (ждёт апрув).
/// Данные — из <c>session/list</c> (живые, закрытые и архивные из хранилища) и живых событий; имя хранится у супервизора
/// (первый промпт, унаследованное при resume или ручное), в оболочке обновляется событием <see cref="SessionViewModel.TitleChanged"/>.
/// Дерево (R0.3): строка с <see cref="ParentId"/>, чей родитель в той же группе, — дочерняя (<see cref="Depth"/> 1, отступ 16 и
/// линия); родитель вне списка (архив, другая группа) — обычная строка. Родитель с дочерними сворачивается (<see cref="IsExpanded"/>).
/// Поиск и свёртка родителя прячет строку (<see cref="IsHidden"/>); закрытые и умершие — тусклые (<see cref="IsDimmed"/>).
/// Раскладку строки (depth/visible) ставит <see cref="ProjectGroupViewModel.Rebuild"/>.
/// </summary>
public sealed class SessionListItemViewModel(string sessionId, string harness, string accountId, string projectPath) : ViewModelBase
{
    private string? _title;
    private string? _model;
    private string? _parentId;
    private string? _projectId;
    private SessionEndReason? _endReason;
    private SessionState _state = SessionState.Idle;
    private DateTime? _lastEventAt;
    private DateTime _createdAt = DateTime.UtcNow;
    private bool _isArchived;
    private int _depth;
    private bool _hasChildren;
    private bool _isExpanded = true;
    private bool _isHidden;

    public string SessionId { get; } = sessionId;

    /// <summary>Главная, которой принадлежит строка: команды сайдбара (открыть, продолжить, архивировать…) биндятся из
    /// шаблона строки и её контекстного меню — попап меню не видит предков основного дерева, поэтому ссылка прямая.</summary>
    public ShellViewModel? Shell { get; internal set; }

    public string Harness { get; private set; } = harness;

    public string AccountId { get; private set; } = accountId;

    public string ProjectPath { get; private set; } = projectPath;

    public string? Title
    {
        get => _title;
        internal set
        {
            if (Set(ref _title, value))
            {
                OnPropertyChanged(nameof(TitleText));
            }
        }
    }

    /// <summary>Чья это продолжение (resume) или дочка — для дерева сайдбара (features 2.6).</summary>
    public string? ParentId
    {
        get => _parentId;
        internal set
        {
            if (Set(ref _parentId, value))
            {
                OnPropertyChanged(nameof(IsChild));
            }
        }
    }

    /// <summary>Проект сайдбара, к которому привязана строка; null — «прочая папка».</summary>
    public string? ProjectId
    {
        get => _projectId;
        internal set => Set(ref _projectId, value);
    }

    /// <summary>Чем кончилась закрытая: <c>closed</c> («закрыта») или <c>processExited</c>/<c>error</c> («умерла»).</summary>
    public SessionEndReason? EndReason
    {
        get => _endReason;
        internal set
        {
            if (Set(ref _endReason, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    public string? Model
    {
        get => _model;
        internal set => Set(ref _model, value);
    }

    public SessionState State
    {
        get => _state;
        internal set
        {
            if (Set(ref _state, value))
            {
                RaiseChanged(nameof(StatusText), nameof(NeedsAttention), nameof(IsLive), nameof(IsDimmed), nameof(CanArchive));
            }
        }
    }

    /// <summary>Процесс ещё есть (не exited) — умрёт при перезапуске супервизора; закрытые строки переживают.</summary>
    public bool IsLive => State != SessionState.Exited;

    /// <summary>Закрытая или умершая — тусклая (имя и точка), но её можно открыть, продолжить, переименовать.</summary>
    public bool IsDimmed => !IsLive;

    /// <summary>В архиве: показана только при включённом «Архив (N)» внизу сайдбара; в группах её нет.</summary>
    public bool IsArchived
    {
        get => _isArchived;
        internal set
        {
            if (Set(ref _isArchived, value))
            {
                OnPropertyChanged(nameof(CanArchive));
            }
        }
    }

    /// <summary>Живую в архив не берём (супервизор откажет) — сначала закрыть.</summary>
    public bool CanArchive => !IsLive && !IsArchived;

    public DateTime? LastEventAt
    {
        get => _lastEventAt;
        internal set
        {
            if (Set(ref _lastEventAt, value))
            {
                OnPropertyChanged(nameof(LastEventText));
            }
        }
    }

    public DateTime CreatedAt
    {
        get => _createdAt;
        internal set => Set(ref _createdAt, value);
    }

    public bool NeedsAttention => State == SessionState.Waiting;

    public string StatusText => State switch
    {
        SessionState.Running => "работает",
        SessionState.Waiting => "ждёт",
        SessionState.Exited => EndReason == SessionEndReason.Closed ? "закрыта" : "умерла",
        _ => "готово",
    };

    /// <summary>Имя или «claude · 14:05», пока имени нет.</summary>
    public string TitleText => string.IsNullOrWhiteSpace(Title) ? $"{Harness} · {Formatting.Time(CreatedAt)}" : Title;

    /// <summary>Время последнего события (или создания): «14:05».</summary>
    public string LastEventText => Formatting.Time(LastEventAt ?? CreatedAt);

    /// <summary>«claude · sonnet-4-5» — под именем.</summary>
    public string Subtitle => Model is { } model ? $"{Harness} · {model}" : Harness;

    /// <summary>Уровень в дереве: 0 — своя строка, 1 — под родителем.</summary>
    public int Depth
    {
        get => _depth;
        internal set
        {
            if (Set(ref _depth, value))
            {
                OnPropertyChanged(nameof(IsChild));
                OnPropertyChanged(nameof(Indent));
            }
        }
    }

    /// <summary>Дочерняя строка (родитель в той же группе) — отступ и вертикальная линия слева.</summary>
    public bool IsChild => _depth > 0;

    /// <summary>Отступ слева: дочерняя — 16 px, своя — 0.</summary>
    public double Indent => _depth * 16;

    /// <summary>Есть дочерние строки в этой группе — у строки шеврон сворачивания.</summary>
    public bool HasChildren
    {
        get => _hasChildren;
        internal set => Set(ref _hasChildren, value);
    }

    /// <summary>Родитель развёрнут (только у строки с дочерними).</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    /// <summary>Строка спрятана: родитель свёрнут или поиск не нашёл.</summary>
    public bool IsHidden
    {
        get => _isHidden;
        internal set => Set(ref _isHidden, value);
    }

    /// <summary>Имя или путь проекта содержит подстроку (без учёта регистра); пустая строка — подходит всё.</summary>
    public bool Matches(string query, string? harness = null) => MatchesHarness(harness)
        && (query.Length == 0
            || (Title?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
            || ProjectPath.Contains(query, StringComparison.OrdinalIgnoreCase));

    /// <summary>Харнес строки — выбранный в фильтре сайдбара (R0.11b); null — любой.</summary>
    private bool MatchesHarness(string? harness) => harness is null || string.Equals(Harness, harness, StringComparison.OrdinalIgnoreCase);

    /// <summary>Строка списка из <c>session/list</c>; обновляет то, что знает супервизор.</summary>
    public void Apply(SessionInfo info)
    {
        Harness = info.Harness;
        AccountId = info.AccountId;
        ProjectPath = info.ProjectPath;
        Model = info.Model;
        Title = info.Title;
        ParentId = info.ParentId;
        ProjectId = info.ProjectId;
        EndReason = info.EndReason;
        State = info.State;
        LastEventAt = info.LastEventAt;
        CreatedAt = info.CreatedAt;
        IsArchived = info.Archived;
        RaiseChanged(nameof(Subtitle));
    }

    public static SessionListItemViewModel From(SessionInfo info)
    {
        var item = new SessionListItemViewModel(info.SessionId, info.Harness, info.AccountId, info.ProjectPath);
        item.Apply(info);
        return item;
    }
}
