using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Строка сайдбара «проект › сессии» (features 4.4, 4.8): имя, харнес, статус, время, «нужно внимание» (ждёт апрув).
/// Данные — из <c>session/list</c> и живых событий; имя в сборке 1 — по первому промпту (в протоколе поля нет).
/// </summary>
public sealed class SessionListItemViewModel(string sessionId, string harness, string accountId, string projectPath) : ViewModelBase
{
    private string? _title;
    private string? _model;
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
                RaiseChanged(nameof(StatusText), nameof(NeedsAttention));
            }
        }
    }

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
        SessionState.Exited => "упала",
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
