namespace Rharness.Presentation.Updates;

/// <summary>Обновление: проверка (руками и при старте), загрузка, перезапуск с предупреждением о живых сессиях.</summary>
public sealed partial class UpdateViewModel
{
    private static readonly TimeSpan AutoCheckInterval = TimeSpan.FromHours(24);

    /// <summary>Проверка при старте (feature 11.2): в фоне и не чаще раза в день — метка <see cref="IUpdateCheckStamp"/>; неудачная проверка метку не ставит.</summary>
    public Task CheckAutoAsync()
    {
        if (!IsInstalled)
        {
            return Task.CompletedTask;
        }

        return _stamp.LastCheckUtc is { } last && DateTime.UtcNow - last < AutoCheckInterval ? Task.CompletedTask : CheckAsync();
    }

    /// <summary>Проверить сейчас (кнопка). Скачанное ранее обновление не теряем, если проверка вернула ту же версию.</summary>
    public async Task CheckAsync()
    {
        if (!IsInstalled)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            if (State != UpdateState.ReadyToRestart)
            {
                State = UpdateState.Checking; // скачанное не теряем из виду, пока идёт проверка
            }

            Error = null;
        });
        try
        {
            var update = await _updater.CheckAsync().ConfigureAwait(false);
            _dispatcher.Post(() => Apply(update));
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
    }

    private void Apply(AvailableUpdate? update)
    {
        if (State == UpdateState.ReadyToRestart && update is { } same && same.Version == Update?.Version)
        {
            return; // уже скачано — «готово к перезапуску» важнее
        }

        Update = update;
        ConfirmBeforeRestart = false;
        State = update is null ? UpdateState.UpToDate : UpdateState.Available;
        _stamp.Save(DateTime.UtcNow);
    }

    /// <summary>«Обновить»: скачано — перезапускаем; доступно — качаем, затем перезапускаем (спросив, если есть живые сессии).</summary>
    public async Task UpdateAsync()
    {
        if (Update is not { } update)
        {
            return;
        }

        if (State != UpdateState.ReadyToRestart)
        {
            var downloaded = await DownloadAsync(update).ConfigureAwait(false);
            if (!downloaded)
            {
                return;
            }
        }

        _dispatcher.Post(RequestRestart);
    }

    /// <summary>Качает с прогрессом; true — скачано, состояние «готово к перезапуску».</summary>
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
            });
            return true;
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
            return false;
        }
    }

    /// <summary>Живые сессии умрут (супервизор — потомок, АДР-002): сначала предупреждение, потом перезапуск.</summary>
    private void RequestRestart()
    {
        if (_hasLiveSessions() && !ConfirmBeforeRestart)
        {
            ConfirmBeforeRestart = true;
            return;
        }

        Restart();
    }

    /// <summary>Возвращает управление только если <see cref="IUpdater.ApplyAndRestart"/> не завершил процесс (фейк в тестах).</summary>
    private Task Restart()
    {
        ConfirmBeforeRestart = false;
        Restarting?.Invoke(); // оболочка освобождает супервизора и сессии
        _updater.ApplyAndRestart(); // управления не вернёт
        return Task.CompletedTask;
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
