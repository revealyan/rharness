namespace Rharness.Presentation.Updates;

/// <summary>Чем кончилась проверка/загрузка обновления (features 5.5).</summary>
public enum UpdateState
{
    /// <summary>Ещё не проверяли (или не установлено).</summary>
    NotChecked,

    Checking,

    /// <summary>Новой версии нет (или она пропущена — <see cref="ClientSettings.SkippedVersion"/>).</summary>
    UpToDate,

    /// <summary>Есть версия X — качаем сразу, состояние транзитное.</summary>
    Available,

    Downloading,

    /// <summary>Скачано — карточка «Пришла обнова X — Обновить?».</summary>
    ReadyToRestart,

    /// <summary>Загрузка сорвалась — карточка «не получилось — повторить», <see cref="UpdateViewModel.Error"/> текстом.</summary>
    DownloadFailed,

    /// <summary>Проверка сорвалась (сеть и т. п.) — только на вкладке «О программе», карточки нет.</summary>
    Failed,
}

/// <summary>
/// Обновление приложения «в один клик» (features 5.5): проверка (руками и в фоне — <see cref="CheckAutoAsync"/>, при старте
/// и каждые 4 часа) → найдено → сразу фоновая загрузка с прогрессом → карточка в сайдбаре и тост «Пришла обнова X» с кнопками
/// «Обновить» (<see cref="UpdateCommand"/>) / «Напомнить позже» (<see cref="RemindLaterCommand"/>) / «Пропустить эту версию»
/// (<see cref="SkipVersionCommand"/>); «Обновить» при живых сессиях сначала спрашивает (<see cref="ConfirmBeforeRestart"/>),
/// затем освобождает супервизора (<see cref="Restarting"/>) и перезапускает через <see cref="IUpdater.ApplyAndRestart"/>.
/// Ничего не блокирует. Presentation знает только <see cref="IUpdater"/>; Velopack — в Desktop.
/// Файлы: команды (это) · .State (свойства) · .Flow (проверка, загрузка, перезапуск) · .Decisions (позже, пропустить,
/// автопроверка, тост после рестарта) · .Toast (всплывающее сообщение) · .Text (тексты UI).
/// </summary>
public sealed partial class UpdateViewModel : ViewModelBase
{
    private readonly IUpdater _updater;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<int> _liveSessionCount;
    private readonly IUpdateCheckStamp _stamp;
    private readonly IClientSettingsStore _settings;
    private readonly Func<DateTime> _utcNow;
    private readonly Func<TimeSpan, Task> _delay;

    /// <param name="liveSessionCount">Сколько живых сессий (закрываются при обновлении) — для вопроса «Обновить?».</param>
    /// <param name="utcNow">Часы (тесты двигают время: «напомнить через день»); по умолчанию UTC.</param>
    /// <param name="delay">Ожидание для автоскрытия тоста (тесты подменяют); по умолчанию <see cref="Task.Delay"/>.</param>
    public UpdateViewModel(IUpdater updater, IUiDispatcher dispatcher, Func<int> liveSessionCount, IUpdateCheckStamp stamp, IClientSettingsStore settings,
        Func<DateTime>? utcNow = null, Func<TimeSpan, Task>? delay = null)
    {
        _updater = updater;
        _dispatcher = dispatcher;
        _liveSessionCount = liveSessionCount;
        _stamp = stamp;
        _settings = settings;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _delay = delay ?? Task.Delay;

        CheckCommand = new RharnessCommand(CheckAsync, () => IsInstalled && !IsBusy, dispatcher);
        UpdateCommand = new RharnessCommand(UpdateAsync, () => IsInstalled && Update is not null && !IsBusy && !ConfirmBeforeRestart
            && State is UpdateState.Available or UpdateState.ReadyToRestart or UpdateState.DownloadFailed, dispatcher);
        ConfirmCommand = new RharnessCommand(Restart, () => ConfirmBeforeRestart, dispatcher);
        CancelRestartCommand = new RharnessCommand(() =>
        {
            ConfirmBeforeRestart = false;
            return Task.CompletedTask;
        }, () => ConfirmBeforeRestart, dispatcher);
        RemindLaterCommand = new RharnessCommand(() =>
        {
            RemindLater();
            return Task.CompletedTask;
        }, () => IsAvailable && State == UpdateState.ReadyToRestart && !_remindLater && !ConfirmBeforeRestart, dispatcher);
        SkipVersionCommand = new RharnessCommand(() =>
        {
            SkipVersion();
            return Task.CompletedTask;
        }, () => IsAvailable && !IsBusy && !ConfirmBeforeRestart, dispatcher);
        DismissToastCommand = new RharnessCommand(() =>
        {
            DismissToast();
            return Task.CompletedTask;
        }, () => IsToastVisible, dispatcher);

        RestorePending(); // поля напрямую — команды уже созданы, свойства дёргают RaiseCanExecuteChanged
        ShowUpdatedToastOnce();
    }

    public RharnessCommand CheckCommand { get; }

    /// <summary>«Обновить»: применить скачанное и перезапустить (докачает, если не успело); при живых сессиях — сначала вопрос.</summary>
    public RharnessCommand UpdateCommand { get; }

    /// <summary>«Обновить» в вопросе «Живых сессий: N — при обновлении они будут закрыты. Обновить?».</summary>
    public RharnessCommand ConfirmCommand { get; }

    /// <summary>«Отмена» в том же вопросе: остаёмся в «готово к перезапуску».</summary>
    public RharnessCommand CancelRestartCommand { get; }

    /// <summary>«Напомнить позже»: карточка уходит на сутки, пакет остаётся скачанным.</summary>
    public RharnessCommand RemindLaterCommand { get; }

    /// <summary>«Пропустить эту версию»: эта версия не показывается, пока не выйдет другая.</summary>
    public RharnessCommand SkipVersionCommand { get; }

    /// <summary>Закрыть тост.</summary>
    public RharnessCommand DismissToastCommand { get; }

    /// <summary>Перед <see cref="IUpdater.ApplyAndRestart"/> (в потоке UI): оболочка освобождает супервизора — сессии закрываются.</summary>
    public event Action? Restarting;

    public bool IsInstalled => _updater.IsInstalled;

    public string CurrentVersion => _updater.CurrentVersion;

    public ClientSettings Settings => _settings.Settings;
}
