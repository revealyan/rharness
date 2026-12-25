namespace Rharness.Presentation.Updates;

/// <summary>Чем кончилась проверка/загрузка обновления (features 11.2, 11.3).</summary>
public enum UpdateState
{
    /// <summary>Ещё не проверяли (или не установлено).</summary>
    NotChecked,

    Checking,

    /// <summary>Новой версии нет.</summary>
    UpToDate,

    /// <summary>Есть версия X — можно качать.</summary>
    Available,

    Downloading,

    /// <summary>Скачано — «Обновить и перезапустить».</summary>
    ReadyToRestart,

    /// <summary>Ошибка — текстом в <see cref="UpdateViewModel.Error"/>.</summary>
    Failed,
}

/// <summary>
/// Обновление приложения: состояния «не проверено / актуально / доступна версия X / скачивание N % / готово к перезапуску /
/// ошибка текстом»; <see cref="CheckCommand"/> — проверить, <see cref="UpdateCommand"/> — «Обновить» (скачать) и
/// «Обновить и перезапустить» (применить); перед применением при живых сессиях — предупреждение
/// (<see cref="ConfirmBeforeRestart"/>, «Продолжить» — <see cref="ConfirmCommand"/>). Автопроверка при старте —
/// <see cref="CheckAutoAsync"/>, не чаще раза в день (<see cref="IUpdateCheckStamp"/>). Presentation знает только
/// <see cref="IUpdater"/>; Velopack — в Desktop. Файлы: состояние (это) · .Flow (проверка, загрузка, перезапуск) · .Text (тексты UI).
/// </summary>
public sealed partial class UpdateViewModel : ViewModelBase
{
    private readonly IUpdater _updater;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<bool> _hasLiveSessions;
    private readonly IUpdateCheckStamp _stamp;
    private UpdateState _state;
    private AvailableUpdate? _update;
    private string? _error;
    private int _progress;
    private bool _confirmBeforeRestart;

    public UpdateViewModel(IUpdater updater, IUiDispatcher dispatcher, Func<bool> hasLiveSessions, IUpdateCheckStamp stamp)
    {
        _updater = updater;
        _dispatcher = dispatcher;
        _hasLiveSessions = hasLiveSessions;
        _stamp = stamp;
        if (updater.IsInstalled && updater.PendingUpdate is { } pending)
        {
            _update = pending;
            _state = UpdateState.ReadyToRestart; // скачали в прошлый раз и не перезапустились
        }

        CheckCommand = new RharnessCommand(CheckAsync, () => IsInstalled && !IsBusy, dispatcher);
        UpdateCommand = new RharnessCommand(UpdateAsync, () => IsInstalled && Update is not null && !IsBusy && !ConfirmBeforeRestart, dispatcher);
        ConfirmCommand = new RharnessCommand(Restart, () => ConfirmBeforeRestart, dispatcher);
        CancelRestartCommand = new RharnessCommand(() =>
        {
            ConfirmBeforeRestart = false;
            return Task.CompletedTask;
        }, () => ConfirmBeforeRestart, dispatcher);
    }

    public RharnessCommand CheckCommand { get; }

    /// <summary>«Обновить» (скачать) → «Обновить и перезапустить» (применить); после загрузки перезапускает сам, спросив при живых сессиях.</summary>
    public RharnessCommand UpdateCommand { get; }

    /// <summary>«Продолжить» в предупреждении «живые сессии умрут».</summary>
    public RharnessCommand ConfirmCommand { get; }

    /// <summary>«Позже» в предупреждении: остаёмся в «готово к перезапуску».</summary>
    public RharnessCommand CancelRestartCommand { get; }

    /// <summary>Перед <see cref="IUpdater.ApplyAndRestart"/> (в потоке UI): оболочка освобождает супервизора — сессии умрут.</summary>
    public event Action? Restarting;

    public bool IsInstalled => _updater.IsInstalled;

    public string CurrentVersion => _updater.CurrentVersion;

    public UpdateState State
    {
        get => _state;
        private set
        {
            if (Set(ref _state, value))
            {
                RaiseChanged(nameof(IsBusy), nameof(IsChecking), nameof(IsDownloading), nameof(IsAvailable), nameof(StatusText), nameof(ActionText), nameof(CardText));
                CheckCommand.RaiseCanExecuteChanged();
                UpdateCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Доступная или скачанная версия.</summary>
    public AvailableUpdate? Update
    {
        get => _update;
        private set
        {
            if (Set(ref _update, value))
            {
                RaiseChanged(nameof(StatusText), nameof(ActionText), nameof(CardText));
                UpdateCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    /// <summary>0…100 во время загрузки.</summary>
    public int Progress
    {
        get => _progress;
        private set
        {
            if (Set(ref _progress, value))
            {
                RaiseChanged(nameof(StatusText), nameof(ActionText), nameof(CardText));
            }
        }
    }

    /// <summary>Живые сессии умрут после перезапуска — ждём «Продолжить»/«Позже».</summary>
    public bool ConfirmBeforeRestart
    {
        get => _confirmBeforeRestart;
        private set
        {
            if (Set(ref _confirmBeforeRestart, value))
            {
                OnPropertyChanged(nameof(CardText));
                CheckCommand.RaiseCanExecuteChanged();
                UpdateCommand.RaiseCanExecuteChanged();
                ConfirmCommand.RaiseCanExecuteChanged();
                CancelRestartCommand.RaiseCanExecuteChanged();
            }
        }
    }
}
