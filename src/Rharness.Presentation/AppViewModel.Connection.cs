using Rharness.Client;
using Rharness.Presentation.Settings;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Presentation;

/// <summary>
/// Соединение с супервизором: фабрика → <see cref="Shell"/>/<see cref="Settings"/> (наполняются до того, как UI их
/// увидит) → «готово» → Connected. События канала приходят в потоке чтения — всё перебрасывается в UI через
/// <see cref="IUiDispatcher"/>; событие одной сессии — в её строку сайдбара и активную сессию; <c>loginFinished</c> —
/// во вкладку Аккаунты; <c>approval/request</c> — в открытую сессию.
/// </summary>
public sealed partial class AppViewModel
{
    private SupervisorClient? _client;
    private bool _disposed;

    /// <summary>Подключённый клиент (диагностика, барьер в тестах); null — не подключены.</summary>
    public SupervisorClient? Client => _client;

    private sealed record Readiness(bool IsConfigured, string? Reason, string[] InstalledHarnesses, AccountInfo[] Accounts);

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
            var shell = new ShellViewModel(client, _dispatcher);
            var settings = new SettingsViewModel(client, _dispatcher);
            await shell.RefreshAsync().ConfigureAwait(false);
            await settings.RefreshAsync().ConfigureAwait(false);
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
        shell.SetLaunchContext(readiness.InstalledHarnesses, readiness.Accounts);
        Shell = shell;
        Settings = settings;
        settings.Changed += OnSettingsChanged;
        var client = _client!;
        client.SessionEventReceived += e => _dispatcher.Post(() => Shell?.OnSessionEvent(e));
        client.ApprovalRequested += request => _dispatcher.Post(() => Shell?.OnApprovalRequested(request));
        client.LoginFinished += notification => _dispatcher.Post(() => Settings?.Accounts.OnLoginFinished(notification));
        client.HandlerFailed += error => Failed?.Invoke(error);
        ApplyReadiness(readiness);
        ConnectionState = ConnectionState.Connected;
        _ = WatchClosedAsync(client);
    }

    /// <summary>«Готово» = рабочий аккаунт (<c>valid</c>) и его харнес установлен; заодно — что подставить в чипы черновика.</summary>
    private static async Task<Readiness> ReadinessAsync(SupervisorClient client)
    {
        var accounts = (await client.Accounts.ListAsync().ConfigureAwait(false)).Accounts;
        var harnesses = (await client.Harnesses.StatusAsync().ConfigureAwait(false)).Harnesses;
        var installed = harnesses.Where(harness => harness.State is HarnessState.Installed or HarnessState.InstalledOutdated)
            .Select(harness => harness.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var working = accounts.Where(account => account.Status == AccountStatus.Valid).ToArray();
        var configured = working.Any(account => installed.Contains(account.Harness));
        var reason = accounts.Length == 0
            ? "нет аккаунта"
            : working.Length == 0
                ? "нет рабочего аккаунта — проверьте его"
                : configured ? null : "харнес не установлен";
        return new Readiness(configured, reason, installed.Order(StringComparer.OrdinalIgnoreCase).ToArray(), accounts);
    }

    private void ApplyReadiness(Readiness readiness)
    {
        IsConfigured = readiness.IsConfigured;
        NotConfiguredReason = readiness.Reason;
        Shell?.SetLaunchContext(readiness.InstalledHarnesses, readiness.Accounts);
    }

    /// <summary>Пересчёт «готово» (после detect/validate/install/login); выполняющийся пересчёт — <see cref="ReadinessRefresh"/>.</summary>
    public Task RefreshReadinessAsync()
    {
        var client = _client;
        if (client is null)
        {
            return Task.CompletedTask;
        }

        return _readinessRefresh = RunAsync(client);

        async Task RunAsync(SupervisorClient current)
        {
            Readiness readiness;
            try
            {
                readiness = await ReadinessAsync(current).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                readiness = new Readiness(false, ErrorText.Describe(e), [], []);
            }

            _dispatcher.Post(() => ApplyReadiness(readiness));
        }
    }

    private void OnSettingsChanged() => _ = RefreshReadinessAsync();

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
        var code = closed.ExitCode?.ToString() ?? "?";
        ConnectionError = closed.StderrTail is { } tail
            ? $"Супервизор вышел (код {code}). stderr: {tail}"
            : $"Супервизор вышел (код {code}).";
        ConnectionState = ConnectionState.Failed;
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
