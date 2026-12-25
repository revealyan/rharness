namespace Rharness.Presentation.Updates;

/// <summary>«Обновить»: докачать при необходимости → вопрос при живых сессиях → освободить супервизора → перезапустить.</summary>
public sealed partial class UpdateViewModel
{
    /// <summary>«Обновить»: доступно или сорвалось — докачиваем; скачано — перезапускаем (спросив, если есть живые сессии).</summary>
    public async Task UpdateAsync()
    {
        if (Update is not { } update)
        {
            return;
        }

        if (State is UpdateState.Available or UpdateState.DownloadFailed)
        {
            if (!await DownloadAsync(update).ConfigureAwait(false))
            {
                return;
            }
        }

        _dispatcher.Post(RequestRestart);
    }

    /// <summary>Живые сессии закроются (супервизор — потомок, АДР-002): сначала вопрос с числом, потом перезапуск.</summary>
    private void RequestRestart()
    {
        var live = _liveSessionCount();
        if (live > 0 && !ConfirmBeforeRestart)
        {
            _liveSessionsAtConfirm = live;
            DismissToast();
            ConfirmBeforeRestart = true;
            return;
        }

        Restart();
    }

    /// <summary>
    /// В потоке UI. Сначала флаг «обновляемся до X» (после рестарта новая версия покажет тост «Обновлено до X»), затем
    /// оболочка освобождает супервизора и сессии (<see cref="Restarting"/>), затем Velopack завершает процесс и перезапускает.
    /// Возвращает управление только если <see cref="IUpdater.ApplyAndRestart"/> не завершил процесс (фейк в тестах).
    /// </summary>
    private Task Restart()
    {
        ConfirmBeforeRestart = false;
        DismissToast();
        if (Update is { } update)
        {
            Settings.UpdatedToVersion = update.Version;
            _settings.Save();
        }

        Restarting?.Invoke(); // оболочка освобождает супервизора и сессии
        _updater.ApplyAndRestart(); // управления не вернёт
        return Task.CompletedTask;
    }
}
