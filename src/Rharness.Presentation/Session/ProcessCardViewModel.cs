using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Панель «Процесс»: PID · жив/умер · код · stderr · перезапуск (features 10.4, 5.6). Данные — из <c>processState</c>
/// (раздел 4); <see cref="IsRunning"/> null — события ещё не было (черновик сессии). «Перезапустить» подключает
/// <see cref="SessionViewModel"/> — в сборке 1 это новая сессия с чистым контекстом в том же проекте.
/// Заголовок и «✕» — у панели dock (<c>DockPanelView</c>), здесь только содержимое.
/// </summary>
public sealed class ProcessCardViewModel() : ViewModelBase
{
    private bool? _isRunning;
    private int? _pid;
    private int? _exitCode;
    private string? _reason;
    private string? _stderrTail;
    private RharnessCommand? _restartCommand;

    /// <summary>null — неизвестно (черновик), true — работает, false — умер.</summary>
    public bool? IsRunning
    {
        get => _isRunning;
        private set
        {
            if (Set(ref _isRunning, value))
            {
                RaiseChanged(nameof(StatusText), nameof(HasExited));
            }
        }
    }

    public int? Pid
    {
        get => _pid;
        private set
        {
            if (Set(ref _pid, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    public int? ExitCode
    {
        get => _exitCode;
        private set
        {
            if (Set(ref _exitCode, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    public string? Reason
    {
        get => _reason;
        private set
        {
            if (Set(ref _reason, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    public string? StderrTail
    {
        get => _stderrTail;
        private set => Set(ref _stderrTail, value);
    }

    public RharnessCommand? RestartCommand
    {
        get => _restartCommand;
        internal set => Set(ref _restartCommand, value);
    }

    public bool HasExited => IsRunning == false;

    /// <summary>«Работает · PID 1234» · «Умер · код 1 — crash» · «—».</summary>
    public string StatusText => IsRunning switch
    {
        true => Pid is { } pid ? $"Работает · PID {pid}" : "Работает",
        false => "Умер · код " + (ExitCode?.ToString() ?? "?") + (Reason is { } reason ? $" — {reason}" : string.Empty),
        _ => "—",
    };

    public void Apply(ProcessStateEvent state)
    {
        IsRunning = state.State == ProcessState.Running;
        Pid = state.Pid;
        ExitCode = state.ExitCode;
        Reason = state.Reason;
        StderrTail = state.StderrTail;
    }

    /// <summary>Новый запуск того же проекта — панель снова «неизвестна» до первого processState.</summary>
    public void Reset()
    {
        IsRunning = null;
        Pid = null;
        ExitCode = null;
        Reason = null;
        StderrTail = null;
    }
}
