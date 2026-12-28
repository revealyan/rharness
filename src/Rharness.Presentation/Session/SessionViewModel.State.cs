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
                RaiseChanged(nameof(StateText), nameof(CanResume)); // CanResume: баннер «Продолжить» только у закрытой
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

    /// <summary>Черновику нужны харнес, аккаунт и проект; живой сессии — чтобы процесс не умер и не закрылся;
    /// в режиме возобновления — всегда (текст уйдёт как <c>session/start</c> с <c>resumeSessionId</c>).</summary>
    public bool CanSend => Composer.CanSend && (IsDraft
        ? Composer.Harness.Selected is not null && Composer.Account.Selected is not null && !string.IsNullOrWhiteSpace(Composer.Project.Value)
        : IsResuming || (!HasEnded && State != SessionState.Exited));

    public bool CanInterrupt => !IsDraft && IsRunning;

    public bool CanEditOnTheFly => CanInterrupt && Composer.CanSend;

    public bool CanRestart => !IsDraft;

    /// <summary>Переносить можно только сессию с id (черновик переносить нечего).</summary>
    public bool CanHandoff => !IsDraft && SessionId is not null;

    public ObservableCollection<TranscriptItem> Transcript { get; } = [];

    public UsageViewModel Usage { get; }

    private void RaiseCommands()
    {
        SendCommand.RaiseCanExecuteChanged();
        InterruptCommand.RaiseCanExecuteChanged();
        EditOnTheFlyCommand.RaiseCanExecuteChanged();
        RestartCommand.RaiseCanExecuteChanged();
        ResumeCommand.RaiseCanExecuteChanged();
        BeginRenameCommand.RaiseCanExecuteChanged();
        RenameCommand.RaiseCanExecuteChanged();
        CancelRenameCommand.RaiseCanExecuteChanged();
        HandoffCommand.RaiseCanExecuteChanged();
    }
}
