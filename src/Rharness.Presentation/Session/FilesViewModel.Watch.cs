namespace Rharness.Presentation.Session;

/// <summary>Слежение панели «Файлы»: открытие панели → дерево + <c>files/watch</c>, <c>files/changed</c> → перечитка, скрытие → <c>files/unwatch</c>.</summary>
public sealed partial class FilesViewModel
{
    private async Task StartAsync(int generation)
    {
        if (_client is null || _projectPath() is not { Length: > 0 } path)
        {
            SetStatus(string.Empty, false);
            return;
        }

        try
        {
            await LoadTreeAsync(path, generation).ConfigureAwait(false);
            if (generation != _generation)
            {
                return; // пока читали, панель скрыли
            }

            await _client.Files.WatchAsync(path).ConfigureAwait(false);
            if (generation != _generation)
            {
                await UnwatchAsync(path).ConfigureAwait(false); // пока подписывались, панель скрыли
                return;
            }

            _watched = path;
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    SetStatus(ErrorText.Describe(e), true);
                }
            });
        }
    }

    /// <summary><c>files/changed</c>: дерево перечитывается (плоский список, раскрытые сохраняются); показанный файл
    /// изменился — просмотр заново. Пустой <paramref name="paths"/> — изменений слишком много, тоже перечитываем.</summary>
    private async Task RefreshAsync(string[] paths)
    {
        if (_client is null || _projectPath() is not { Length: > 0 } path)
        {
            return;
        }

        var shown = Preview?.Path;
        try
        {
            await LoadTreeAsync(path, _generation).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // не перечиталось — оставляем как есть, следующее изменение попробует снова
        }

        // дерево применится в dispatcher раньше этого вызова (ApplyTree запощен первым, очередь FIFO)
        if (shown is { } file && Preview is { NeedsContent: true } && (paths.Length == 0 || paths.Contains(file)))
        {
            _dispatcher.Post(() =>
            {
                if (Preview?.Path == file && Roots.SelectMany(Descendants).FirstOrDefault(node => node.Path == file) is { } node)
                {
                    _ = ShowPreviewAsync(node);
                }
            });
        }
    }

    private void StopWatching()
    {
        if (_watched is { } path)
        {
            _watched = null;
            _ = UnwatchAsync(path);
        }
    }

    private async Task UnwatchAsync(string path)
    {
        try
        {
            if (_client is not null)
            {
                await _client.Files.UnwatchAsync(path).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // канал закрыт или проект ушёл — подписка погаснет сама
        }
    }
}
