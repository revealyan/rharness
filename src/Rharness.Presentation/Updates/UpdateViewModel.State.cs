namespace Rharness.Presentation.Updates;

/// <summary>Состояние обновления: свойства и вычисляемые признаки; всё меняется в потоке UI (через <see cref="IUiDispatcher.Post"/>).</summary>
public sealed partial class UpdateViewModel
{
    private UpdateState _state;
    private AvailableUpdate? _update;
    private string? _error;
    private int _progress;
    private bool _confirmBeforeRestart;
    private int _liveSessionsAtConfirm;
    private bool _remindLater;

    /// <summary>Скачанное в прошлый раз и не применённое — сразу «готово»; отложенное («напомнить позже») — снова скрыто.</summary>
    private void RestorePending()
    {
        if (_updater.IsInstalled && _updater.PendingUpdate is { } pending)
        {
            _update = pending;
            _state = UpdateState.ReadyToRestart;
        }

        if (Settings.RemindAfterUtc is { } until && until > _utcNow())
        {
            _remindLater = true;
        }
        else
        {
            Settings.RemindAfterUtc = null; // истекло или никуда не указывало
        }
    }

    public UpdateState State
    {
        get => _state;
        private set
        {
            if (Set(ref _state, value))
            {
                RaiseChanged(nameof(IsBusy), nameof(IsChecking), nameof(IsDownloading), nameof(IsAvailable), nameof(HasUpdate), nameof(StatusText), nameof(ActionText), nameof(CardText));
                RefreshCommands();
            }
        }
    }

    /// <summary>Доступная, скачанная или пропущенная версия.</summary>
    public AvailableUpdate? Update
    {
        get => _update;
        private set
        {
            if (Set(ref _update, value))
            {
                RaiseChanged(nameof(IsAvailable), nameof(HasUpdate), nameof(StatusText), nameof(ActionText), nameof(CardText));
                RefreshCommands();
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

    /// <summary>Живые сессии закроются после перезапуска — ждём «Обновить»/«Отмена»; число — <see cref="LiveSessionsAtConfirm"/>.</summary>
    public bool ConfirmBeforeRestart
    {
        get => _confirmBeforeRestart;
        private set
        {
            if (Set(ref _confirmBeforeRestart, value))
            {
                RaiseChanged(nameof(CardText), nameof(IsToastVisible));
                RefreshCommands();
            }
        }
    }

    /// <summary>Сколько живых сессий было на момент вопроса — в тексте «Живых сессий: N …».</summary>
    public int LiveSessionsAtConfirm => _liveSessionsAtConfirm;

    /// <summary>Карточка «напомнить позже» отложена (до <see cref="ClientSettings.RemindAfterUtc"/>); пакет уже скачан.</summary>
    private bool IsPostponed
    {
        get => _remindLater;
        set
        {
            if (Set(ref _remindLater, value))
            {
                RaiseChanged(nameof(IsAvailable), nameof(StatusText));
                RefreshCommands();
            }
        }
    }

    public bool IsBusy => State is UpdateState.Checking or UpdateState.Downloading;

    public bool IsChecking => State == UpdateState.Checking;

    public bool IsDownloading => State == UpdateState.Downloading;

    /// <summary>Карточка в сайдбаре: есть что показать — скачивается, готово (и не отложено) или не получилось скачать.</summary>
    public bool IsAvailable => IsInstalled && Update is not null && !_remindLater
        && State is UpdateState.Available or UpdateState.Downloading or UpdateState.ReadyToRestart or UpdateState.DownloadFailed;

    private void RefreshCommands()
    {
        CheckCommand.RaiseCanExecuteChanged();
        UpdateCommand.RaiseCanExecuteChanged();
        ConfirmCommand.RaiseCanExecuteChanged();
        CancelRestartCommand.RaiseCanExecuteChanged();
        RemindLaterCommand.RaiseCanExecuteChanged();
        SkipVersionCommand.RaiseCanExecuteChanged();
        DismissToastCommand.RaiseCanExecuteChanged();
    }
}
