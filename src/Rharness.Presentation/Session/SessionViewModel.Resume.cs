using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Продолжение закрытой или умершей сессии (features 7.2, R0.5). ? решение дочки: «Продолжить» не запускает харнес
/// сразу, а переводит сессию в режим возобновления — композер открыт, статус «готово»; первое сообщение уходит как
/// <c>session/start</c> с <c>resumeSessionId</c> и <c>prompt</c> (Claude Code не присылает init без хода — проверено на
/// 2.1.229), транскрипт продолжается в том же окне. Если текст уже набран — уходит сразу.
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
                RaiseCommands();
            }
        }
    }

    /// <summary>Продолжить можно закрытую или умершую сессию с id; черновик и живая — нет.</summary>
    public bool CanResume => !IsDraft && !IsResuming && State == SessionState.Exited;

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
