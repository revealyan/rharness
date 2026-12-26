using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Продолжение закрытой или умершей сессии (features 7.2, 2.12, R0.5). ? решение дочки: «Продолжить» не запускает харнес
/// сразу, а переводит сессию в режим возобновления — композер открыт, статус «готово»; первое сообщение уходит как
/// <c>session/start</c> с <c>resumeSessionId</c> и <c>prompt</c> (Claude Code не присылает init без хода — проверено на
/// 2.1.229), транскрипт продолжается в том же окне. Если текст уже набран — уходит сразу.
/// R0.3: «Отмена» в композере (<see cref="CancelResumeCommand"/>) выходит из режима — сессия снова закрытая, только для
/// чтения; оболочка (<see cref="ResumeCancelled"/>) делает активной новую сессию.
/// </summary>
public sealed partial class SessionViewModel
{
    private string? _resumeId;
    private bool _isResuming;

    /// <summary>Режим возобновления: ждём первое сообщение, оно уйдёт как <c>session/start</c> с <c>resumeSessionId</c>.</summary>
    public bool IsResuming
    {
        get => _isResuming;
        private set
        {
            if (Set(ref _isResuming, value))
            {
                OnPropertyChanged(nameof(CanResume)); // баннер «Сессия закрыта» в композере уходит
                RaiseCommands();
                CancelResumeCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Продолжить можно закрытую или умершую сессию с id; черновик и живая — нет. Уведомляется при смене
    /// <see cref="State"/> и <see cref="IsResuming"/>: композер по нему показывает баннер «Сессия закрыта → Продолжить».</summary>
    public bool CanResume => !IsDraft && !IsResuming && State == SessionState.Exited;

    /// <summary>Отмена возобновления: режим выключен, сессия вернулась в закрытое состояние.</summary>
    public event Action<SessionViewModel>? ResumeCancelled;

    public RharnessCommand CancelResumeCommand { get; }

    private bool CanCancelResume => IsResuming;

    private void CancelResume()
    {
        if (!IsResuming)
        {
            return;
        }

        _resumeId = null;
        IsResuming = false;
        HasEnded = true;
        IsRunning = false;
        State = SessionState.Exited;
        Composer.Error = null;
        ResumeCancelled?.Invoke(this);
    }

    public async Task ResumeAsync()
    {
        if (!CanResume)
        {
            return;
        }

        _resumeId = SessionId;
        IsResuming = true;
        HasEnded = false;
        IsRunning = false;
        State = SessionState.Idle;
        if (Composer.CanSend)
        {
            await SendAsync().ConfigureAwait(false);
        }
    }
}
