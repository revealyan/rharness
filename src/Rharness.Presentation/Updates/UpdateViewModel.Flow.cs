namespace Rharness.Presentation.Updates;

/// <summary>Обновление: проверка (в фоне и руками) → сразу загрузка с прогрессом → карточка «Пришла обнова X».</summary>
public sealed partial class UpdateViewModel
{
    /// <summary>Период фоновой проверки: при старте (через ~10 с, заводит Desktop) и далее каждые 4 часа.</summary>
    public static readonly TimeSpan AutoCheckInterval = TimeSpan.FromHours(4);

    /// <summary>
    /// Очередной тик фоновой проверки: истёкшее «напомнить позже» возвращает карточку; занято, выключенная автопроверка
    /// или не прошло 4 часа — ничего; неудачная проверка метку не ставит. Ошибки — только на вкладке «О программе».
    /// </summary>
    public Task CheckAutoAsync()
    {
        if (!IsInstalled || IsBusy)
        {
            return Task.CompletedTask;
        }

        if (IsPostponed && Settings.RemindAfterUtc is { } until && _utcNow() >= until)
        {
            EndRemindLater(); // сутки прошли — карточка снова видна, пакет уже скачан
        }

        if (!Settings.AutoCheckUpdates)
        {
            return Task.CompletedTask;
        }

        return _stamp.LastCheckUtc is { } last && _utcNow() - last < AutoCheckInterval ? Task.CompletedTask : CheckAsync();
    }

    /// <summary>
    /// Проверить сейчас (кнопка и фон): найдено — сразу качаем (без вопроса), скачано — карточка «Пришла обнова X».
    /// Скачанное ранее обновление не теряем, если проверка вернула ту же версию. Команда занята всю загрузку: кнопка
    /// «Проверить обновления» погашена, пока качает.
    /// </summary>
    public async Task CheckAsync()
    {
        if (!IsInstalled)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            if (State is not (UpdateState.ReadyToRestart or UpdateState.Downloading))
            {
                State = UpdateState.Checking; // скачанное не теряем из виду, пока идёт проверка
            }

            Error = null;
            ConfirmBeforeRestart = false;
        });
        AvailableUpdate? update;
        try
        {
            update = await _updater.CheckAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
            return;
        }

        // решение «качать» принимает UI-поток (там состояние); ждём его и при реальном диспетчере
        var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dispatcher.Post(() =>
        {
            try
            {
                decision.SetResult(Apply(update));
            }
            catch (Exception e)
            {
                decision.SetException(e);
            }
        });
        if (await decision.Task.ConfigureAwait(false) && update is { } fresh)
        {
            await DownloadAsync(fresh).ConfigureAwait(false);
        }
    }

    /// <summary>В потоке UI; true — качать (новая версия, не пропущенная, ещё не скачанная).</summary>
    private bool Apply(AvailableUpdate? update)
    {
        if (State == UpdateState.ReadyToRestart && update is { } same && same.Version == Update?.Version)
        {
            return false; // уже скачано — «готово к перезапуску» важнее
        }

        if (update?.Version != Update?.Version)
        {
            IsPostponed = false; // другая версия — отложенное про старую не действует
            Settings.RemindAfterUtc = null;
        }

        Update = update;
        ConfirmBeforeRestart = false;
        var skipped = update is { } version && version.Version == Settings.SkippedVersion;
        State = update is null || skipped ? UpdateState.UpToDate : UpdateState.Available;
        _stamp.Save(_utcNow());
        return State == UpdateState.Available;
    }

    /// <summary>Качает с прогрессом; true — скачано, состояние «готово к перезапуску» + тост «Пришла обнова X».</summary>
    private async Task<bool> DownloadAsync(AvailableUpdate update)
    {
        _dispatcher.Post(() =>
        {
            State = UpdateState.Downloading;
            Progress = 0;
            Error = null;
        });
        try
        {
            await _updater.DownloadAsync(update, new RelayedProgress(percent => _dispatcher.Post(() => Progress = percent))).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Progress = 100;
                State = UpdateState.ReadyToRestart;
                Announce(update);
            });
            return true;
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                Error = ErrorText.Describe(e);
                State = UpdateState.DownloadFailed;
            });
            return false;
        }
    }

    private void Fail(Exception error)
    {
        Error = ErrorText.Describe(error);
        State = UpdateState.Failed;
    }

    private sealed class RelayedProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
