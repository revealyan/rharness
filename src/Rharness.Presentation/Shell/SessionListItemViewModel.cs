using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Строка сайдбара «проект › сессии» (features 4.4, 4.8, 7.2): имя, харнес, статус, время, «нужно внимание» (ждёт апрув).
/// Данные — из <c>session/list</c> (живые и закрытые из хранилища) и живых событий; имя хранится у супервизора
/// (первый промпт, унаследованное при resume или ручное), в оболочке обновляется событием <see cref="SessionViewModel.TitleChanged"/>.
/// </summary>
public sealed class SessionListItemViewModel(string sessionId, string harness, string accountId, string projectPath) : ViewModelBase
{
    private string? _title;
    private string? _model;
    private string? _parentId;
    private SessionEndReason? _endReason;
    private SessionState _state = SessionState.Idle;
    private DateTime? _lastEventAt;
    private DateTime _createdAt = DateTime.UtcNow;

    public string SessionId { get; } = sessionId;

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

    /// <summary>Чья это продолжение (resume) — для дерева дочек позже (features 2.6).</summary>
    public string? ParentId
    {
        get => _parentId;
        internal set => Set(ref _parentId, value);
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
                RaiseChanged(nameof(StatusText), nameof(NeedsAttention), nameof(IsLive));
            }
        }
    }

    /// <summary>Процесс ещё есть (не exited) — умрёт при перезапуске супервизора; закрытые строки переживают.</summary>
    public bool IsLive => State != SessionState.Exited;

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

    /// <summary>Строка списка из <c>session/list</c>; обновляет то, что знает супервизор.</summary>
    public void Apply(SessionInfo info)
    {
        Harness = info.Harness;
        AccountId = info.AccountId;
        ProjectPath = info.ProjectPath;
        Model = info.Model;
        Title = info.Title;
        ParentId = info.ParentId;
        EndReason = info.EndReason;
        State = info.State;
        LastEventAt = info.LastEventAt;
        CreatedAt = info.CreatedAt;
        RaiseChanged(nameof(Subtitle));
    }

    public static SessionListItemViewModel From(SessionInfo info)
    {
        var item = new SessionListItemViewModel(info.SessionId, info.Harness, info.AccountId, info.ProjectPath);
        item.Apply(info);
        return item;
    }
}
