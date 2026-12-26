using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>Действия блока «Архив и хранение»: статистика и список закрытых (при открытии), чистка (dry run → подтверждение), экспорт, вакуум, очистка.</summary>
public sealed partial class SupervisorTabViewModel
{
    private async Task RefreshStorageAsync()
    {
        try
        {
            var stats = await _client.Storage.StatsAsync().ConfigureAwait(false);
            var sessions = await _client.Sessions.ListAsync(includeArchived: true).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Stats = stats;
                ClosedSessions = sessions.Sessions
                    .Where(session => session.State == SessionState.Exited)
                    .OrderByDescending(session => session.LastEventAt ?? session.CreatedAt)
                    .Select(session => new ChipOption<string>(session.SessionId, (session.Title ?? session.SessionId) + " · " + (session.LastEventAt ?? session.CreatedAt).ToLocalTime().ToString("dd.MM HH:mm")))
                    .ToArray();
                OnPropertyChanged(nameof(HasClosedSessions));
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
    }

    public bool HasClosedSessions => ClosedSessions.Count > 0;

    /// <summary>Dry run — только посчитать и показать; подтверждение — удалить и обновить статистику.</summary>
    private async Task PruneAsync(bool dryRun)
    {
        try
        {
            var result = await _client.Storage.PruneAsync(PruneDays, dryRun).ConfigureAwait(false);
            if (dryRun)
            {
                _dispatcher.Post(() =>
                {
                    if (result.DeletedSessions == 0)
                    {
                        PrunePreviewText = null; // удалять нечего — кнопки «Удалить» не предлагаем
                        StorageText = $"Старше {PruneDays} дней ничего нет.";
                        return;
                    }

                    PrunePreviewText = $"Старше {PruneDays} дней будет удалено: {Formatting.Count(result.DeletedSessions, "сессия", "сессии", "сессий")}, {Formatting.Count((int)Math.Min(result.DeletedEvents, int.MaxValue), "событие", "события", "событий")}.";
                });
                return;
            }

            await RefreshStorageAsync().ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                PrunePreviewText = null;
                StorageText = "Удалено: " + Formatting.Count(result.DeletedSessions, "сессия", "сессии", "сессий") + ", " + Formatting.Count((int)Math.Min(result.DeletedEvents, int.MaxValue), "событие", "события", "событий");
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                PrunePreviewText = null;
                Fail(e);
            });
        }
    }

    /// <summary>Экспорт выбранной закрытой сессии в JSONL: путь — в текст блока, открыть каталог — кнопкой «каталог данных».</summary>
    private async Task ExportAsync()
    {
        if (SelectedExportSession is not { } selected)
        {
            return;
        }

        try
        {
            var result = await _client.Storage.ExportAsync(selected.Value).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                ExportPathText = result.Path;
                StorageText = "Экспортировано событий: " + result.Events;
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
    }

    private async Task VacuumAsync()
    {
        try
        {
            var stats = await _client.Storage.StatsAsync().ConfigureAwait(false); // размер до — для подписи
            await _client.Storage.VacuumAsync().ConfigureAwait(false);
            await RefreshStorageAsync().ConfigureAwait(false);
            _dispatcher.Post(() => StorageText = $"База перестроена: {Formatting.Bytes(stats.DbSizeBytes)} → {DbSizeText}");
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
    }

    /// <summary><c>confirm: true</c> обязателен (protocol §13): всё, кроме живых, с историей.</summary>
    private async Task ClearAsync()
    {
        try
        {
            var result = await _client.Storage.ClearAsync(confirm: true).ConfigureAwait(false);
            await RefreshStorageAsync().ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                IsClearConfirming = false;
                StorageText = "Удалено всё, кроме живых: " + Formatting.Count(result.DeletedSessions, "сессия", "сессии", "сессий") + ", " + Formatting.Count((int)Math.Min(result.DeletedEvents, int.MaxValue), "событие", "события", "событий");
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                IsClearConfirming = false;
                Fail(e);
            });
        }
    }
}
