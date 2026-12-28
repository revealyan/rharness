using Rharness.Client;
using Rharness.Presentation.Settings;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Presentation;

/// <summary>
/// Соединение с супервизором: фабрика → <see cref="Shell"/>/<see cref="Settings"/> (наполняются до того, как UI их
/// увидит; аккаунты обнаруживаются сами — первый запуск из коробки) → «готово» (AppViewModel.Readiness) → Connected.
/// События канала приходят в потоке чтения — всё
/// перебрасывается в UI через <see cref="IUiDispatcher"/>: событие сессии — в её строку сайдбара и активную сессию;
/// <c>loginFinished</c> — во вкладку Аккаунты; <c>approval/request</c> — в открытую сессию.
/// </summary>
public sealed partial class AppViewModel : ViewModelBase, IAsyncDisposable
{
    private SupervisorClient? _client;
    private bool _disposed;

    /// <summary>Подключённый клиент (диагностика, барьер в тестах); null — не подключены.</summary>
    public SupervisorClient? Client => _client;

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        if (ConnectionState is ConnectionState.Connecting or ConnectionState.Connected)
        {
            return;
        }

        ConnectionState = ConnectionState.Connecting;
        ConnectionError = null;
        SupervisorClient? client = null;
        try
        {
            client = await _factory.CreateAsync(ct).ConfigureAwait(false);
            var shell = new ShellViewModel(client, _dispatcher, _folderPicker, _layoutStore);
            var settings = new SettingsViewModel(client, _dispatcher, Update, _clientSettings);
            await shell.RefreshAsync().ConfigureAwait(false);
            await settings.RefreshAsync().ConfigureAwait(false);
            await settings.Accounts.DetectAsync().ConfigureAwait(false); // из коробки: аккаунты ищем сами, не ждём кнопки «Обнаружить»
            var readiness = await ReadinessAsync(client).ConfigureAwait(false);
            _client = client;
            _dispatcher.Post(() => Attach(shell, settings, readiness));
        }
        catch (Exception e)
        {
            if (client is not null)
            {
                await client.DisposeAsync().ConfigureAwait(false);
            }

            var text = ErrorText.Describe(e);
            _dispatcher.Post(() =>
            {
                ConnectionError = text;
                ConnectionState = ConnectionState.Failed;
            });
        }
    }

    private void Attach(ShellViewModel shell, SettingsViewModel settings, Readiness readiness)
    {
        ApplyReadiness(shell, readiness);
        Shell = shell;
        Settings = settings;
        settings.Changed += OnSettingsChanged;
        var client = _client!;
        client.SessionEventReceived += e => _dispatcher.Post(() => Shell?.OnSessionEvent(e));
        client.ApprovalRequested += request => _dispatcher.Post(() => Shell?.OnApprovalRequested(request));
        client.LoginFinished += notification => _dispatcher.Post(() => Settings?.Accounts.OnLoginFinished(notification));
        client.SessionRenamed += notification => _dispatcher.Post(() => Shell?.OnSessionRenamed(notification)); // R0.5c: имя от модели / rename в другом клиенте
        client.UserMessageReturned += notification => _dispatcher.Post(() => Shell?.OnUserMessageReturned(notification)); // R0.4: Esc вернул реплику из очереди
        shell.Notification += text => Toast.Show(text); // R0.4: общий тост (события сессий уже в UI-потоке)
        shell.HarnessInstallRequested += harness => _ = InstallHarnessAsync(harness); // R0.11b: серый «не установлен → Установить» в чипе
        client.HandlerFailed += error => Failed?.Invoke(error);
        ConnectionState = ConnectionState.Connected;
        _ = WatchClosedAsync(client);
    }

    /// <summary>Исключение в обработчике события канала или сбой I/O — в лог оболочки.</summary>
    public event Action<Exception>? Failed;

    public async Task ReconnectAsync()
    {
        var old = _client;
        _client = null;
        if (old is not null)
        {
            await old.DisposeAsync().ConfigureAwait(false); // WatchClosed увидит чужого клиента и промолчит
        }

        Shell = null;
        Settings = null;
        await ConnectAsync().ConfigureAwait(false);
    }

    private async Task WatchClosedAsync(SupervisorClient client)
    {
        try
        {
            var closed = await client.Closed.ConfigureAwait(false);
            _dispatcher.Post(() => OnSupervisorClosed(closed, client));
        }
        catch (Exception)
        {
            // наблюдение за закрытием — не критично
        }
    }

    private void OnSupervisorClosed(TransportClosed closed, SupervisorClient client)
    {
        if (_disposed || !ReferenceEquals(_client, client))
        {
            return;
        }

        _client = null;
        Shell = null;
        Settings = null;
        IsConfigured = false;
        if (client.Mode == SupervisorMode.Standalone)
        {
            // отдельный процесс: канал оборвался, а процесс (и его сессии) может быть жив — «Переподключиться» идёт к тому же пайпу
            ConnectionError = "Канал с супервизором (отдельный процесс) оборвался. Если процесс жив, сессии продолжают работать — переподключитесь.";
            ConnectionState = ConnectionState.Lost;
            return;
        }

        var code = closed.ExitCode?.ToString() ?? "?";
        ConnectionError = closed.StderrTail is { } tail
            ? $"Супервизор вышел (код {code}). stderr: {tail}"
            : $"Супервизор вышел (код {code}).";
        ConnectionState = ConnectionState.Failed;
    }

    /// <summary>
    /// Освободить супервизора перед перезапуском оболочки (обновление приложения). В standalone — сначала <c>supervisor/shutdown</c>
    /// по каналу: иначе Velopack перезапустит оболочку, а старый супервизор останется с сессиями и заблокирует свой файл; в child —
    /// как <see cref="DisposeAsync"/> (EOF на stdin = тот же shutdown). В остальном закрытие окна в standalone — только
    /// отключение: супервизор и сессии живут, таймаут простоя — на супервизоре.
    /// </summary>
    public async ValueTask DisposeForRestartAsync()
    {
        if (_client is { Mode: SupervisorMode.Standalone } standalone)
        {
            try
            {
                await standalone.Lifecycle.ShutdownAsync(graceMs: 2000).ConfigureAwait(false);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // супервизор уже не отвечает — отключимся как обычно
            }
        }

        await DisposeAsync().ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        var client = _client;
        _client = null;
        if (client is not null)
        {
            await client.DisposeAsync().ConfigureAwait(false);
        }
    }
}
