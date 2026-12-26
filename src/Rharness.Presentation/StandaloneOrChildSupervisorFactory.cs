using Rharness.Client;
using Rharness.Protocol;
using Rharness.Presentation.Updates;

namespace Rharness.Presentation;

/// <summary>
/// Фабрика по настройке <see cref="ClientSettings.SupervisorMode"/> (АДР-002, R0.5b). <c>standalone</c> (по умолчанию):
/// сначала пробуем подключиться к уже работающему супервизору по паре пайпов (окно открыли снова — сессии живы); не вышло —
/// запускаем <c>rharness-supervisor --standalone</c> отдельным процессом без окна (каталог данных — <see cref="DataRoot"/>,
/// как у оболочки) и подключаемся с повтором <see cref="SpawnRetries"/> × <see cref="AttachAttempt"/>. Любая неудача пайпа —
/// откат на потомка (как раньше) с записью в лог; <c>child</c> — сразу потомок (<see cref="SpawnSupervisorFactory"/>).
/// Подключение и запуск подменяются в тестах.
/// </summary>
public sealed class StandaloneOrChildSupervisorFactory : ISupervisorFactory
{
    /// <summary>Бюджет одной попытки подключения (пайпов нет или заняты — повторяем внутри с шагом 100 мс).</summary>
    public static readonly TimeSpan AttachAttempt = TimeSpan.FromMilliseconds(300);

    /// <summary>Попыток подключения после запуска процесса (с паузой <see cref="AttachAttempt"/> между ними).</summary>
    public const int SpawnRetries = 10;

    private readonly IClientSettingsStore _settings;
    private readonly string? _dataRoot;
    private readonly TimeSpan _attachAttempt;
    private readonly Func<CancellationToken, Task<SupervisorClient>> _attach;
    private readonly Action _spawn;
    private readonly Func<CancellationToken, Task<SupervisorClient>> _child;
    private readonly Action<string>? _log;

    /// <param name="settings">Настройки клиента — читаем <see cref="ClientSettings.SupervisorMode"/>.</param>
    /// <param name="locator">Где искать <c>rharness-supervisor.exe</c>; null — настройка, переменные окружения, папка оболочки.</param>
    /// <param name="dataRoot">Каталог данных, который передать супервизору (<c>--root</c>); null — супервизор берёт свой (<c>RHARNESS_DATA_DIR</c> или <c>%LOCALAPPDATA%</c>).</param>
    /// <param name="log">Куда писать про откат на потомка; null — молча.</param>
    public StandaloneOrChildSupervisorFactory(IClientSettingsStore settings, ISupervisorLocator? locator = null, string? dataRoot = null, Action<string>? log = null)
        : this(settings, dataRoot, log,
            attach: ct => SupervisorClient.AttachAsync(connectTimeout: AttachAttempt, ct: ct),
            spawn: () => SpawnStandalone(locator ?? new SupervisorLocator(), dataRoot),
            child: ct => new SpawnSupervisorFactory(locator).CreateAsync(ct), AttachAttempt)
    {
    }

    private StandaloneOrChildSupervisorFactory(IClientSettingsStore settings, string? dataRoot, Action<string>? log,
        Func<CancellationToken, Task<SupervisorClient>> attach, Action spawn, Func<CancellationToken, Task<SupervisorClient>> child, TimeSpan attachAttempt)
    {
        _settings = settings;
        _dataRoot = dataRoot;
        _log = log;
        _attachAttempt = attachAttempt;
        _attach = attach;
        _spawn = spawn;
        _child = child;
    }

    /// <summary>Тестам: свои подключение, запуск и потомок; пауза между попытками — короткая.</summary>
    public static StandaloneOrChildSupervisorFactory ForTest(IClientSettingsStore settings,
        Func<CancellationToken, Task<SupervisorClient>> attach, Action spawn, Func<CancellationToken, Task<SupervisorClient>> child, Action<string>? log = null) =>
        new(settings, null, log, attach, spawn, child, TimeSpan.FromMilliseconds(10));

    /// <summary>Каталог данных, который получают пайпы супервизора (<c>--root</c>); null — по умолчанию.</summary>
    public string? DataRoot => _dataRoot;

    /// <inheritdoc />
    public async Task<SupervisorClient> CreateAsync(CancellationToken ct = default)
    {
        if (_settings.Settings.SupervisorMode == SupervisorMode.Standalone)
        {
            if (await TryStandaloneAsync(ct).ConfigureAwait(false) is { } attached)
            {
                return attached;
            }
        }

        return await _child(ct).ConfigureAwait(false);
    }

    private async Task<SupervisorClient?> TryStandaloneAsync(CancellationToken ct)
    {
        Exception? last = null;
        try
        {
            return await _attach(ct).ConfigureAwait(false); // уже работает (окно открыли снова)?
        }
        catch (Exception e) when (IsAttachFailure(e))
        {
            last = e;
        }

        try
        {
            _spawn();
        }
        catch (Exception e)
        {
            Log($"standalone: не удалось запустить супервизора отдельным процессом ({e.Message}) — работаем с потомком");
            return null;
        }

        for (var attempt = 1; attempt <= SpawnRetries; attempt++)
        {
            await Task.Delay(_attachAttempt, ct).ConfigureAwait(false);
            try
            {
                return await _attach(ct).ConfigureAwait(false);
            }
            catch (Exception e) when (IsAttachFailure(e))
            {
                last = e;
            }
        }

        Log($"standalone: супервизор не ответил на пайпах за {SpawnRetries} попыток ({last?.Message}) — работаем с потомком");
        return null;
    }

    /// <summary>Пайпов нет / заняты (таймаут), труба оборвалась, канал закрылся до рукопожатия — повторы и откат; остальное (отмена, версия протокола) — наружу.</summary>
    private static bool IsAttachFailure(Exception error) =>
        error is TimeoutException or IOException or ChannelClosedException;

    private static void SpawnStandalone(ISupervisorLocator locator, string? dataRoot) =>
        SupervisorLauncher.StartStandalone(locator, pipeName: null, dataRoot);

    private void Log(string message) => _log?.Invoke("rharness: " + message);
}
