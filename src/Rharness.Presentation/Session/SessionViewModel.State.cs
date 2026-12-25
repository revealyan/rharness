using System.Collections.ObjectModel;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>Состояние сессии и условия команд; коллекции транскрипта, карточек и usage.</summary>
public sealed partial class SessionViewModel
{
    private SessionState _state = SessionState.Idle;
    private bool _isRunning;
    private bool _hasEnded;
    private DateTime? _lastEventAt;
    private TaskCompletionSource _turnEnded = NewTurnSignal();

    /// <summary>idle · running (идёт ход) · waiting (ждёт апрув) · exited.</summary>
    public SessionState State
    {
        get => _state;
        private set
        {
            if (Set(ref _state, value))
            {
                RaiseChanged(nameof(StateText));
                RaiseCommands();
            }
        }
    }

    public string StateText => State switch
    {
        SessionState.Running => "работает",
        SessionState.Waiting => "ждёт",
        SessionState.Exited => "упала",
        _ => "готово",
    };

    /// <summary>Ход идёт: от отправки до turnEnd.</summary>
    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (Set(ref _isRunning, value))
            {
                RaiseCommands();
            }
        }
    }

    /// <summary>Пришло sessionEnd — событий больше не будет.</summary>
    public bool HasEnded
    {
        get => _hasEnded;
        private set
        {
            if (Set(ref _hasEnded, value))
            {
                RaiseCommands();
            }
        }
    }

    public DateTime? LastEventAt
    {
        get => _lastEventAt;
        private set => Set(ref _lastEventAt, value);
    }

    /// <summary>Черновику нужны харнес, аккаунт и проект; живой сессии — чтобы процесс не умер и не закрылся.</summary>
    public bool CanSend => Composer.CanSend && !HasEnded && State != SessionState.Exited
        && (IsDraft ? Composer.Harness.Selected is not null && Composer.Account.Selected is not null && !string.IsNullOrWhiteSpace(Composer.Project.Value) : true);

    public bool CanInterrupt => !IsDraft && IsRunning;

    public bool CanEditOnTheFly => CanInterrupt && Composer.CanSend;

    public bool CanRestart => !IsDraft;

    public ObservableCollection<TranscriptItem> Transcript { get; } = [];

    public CardsViewModel Cards { get; }

    public UsageViewModel Usage { get; }

    private void RaiseCommands()
    {
        SendCommand.RaiseCanExecuteChanged();
        InterruptCommand.RaiseCanExecuteChanged();
        EditOnTheFlyCommand.RaiseCanExecuteChanged();
        RestartCommand.RaiseCanExecuteChanged();
    }
}
