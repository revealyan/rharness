using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Вкладка «Супервизор» (features 4.37, страница «О супервизоре»): режим (child · stdio), pid, версия, аптайм, пути, живые
/// сессии, хвост лога (<c>supervisor/logs/tail</c>); «Завершить супервизор» — с inline-подтверждением (<c>supervisor/shutdown</c>:
/// сессии закроются, канал упадёт, приложение предложит переподключиться); «Перезапустить» выключено — в child-режиме
/// перезапускает оболочка (<c>supervisor/restart</c> честно отвечает <c>restartSupported: false</c>) — SupervisorTabViewModel.Shutdown.cs.
/// Блок хранения — SupervisorTabViewModel.Storage.cs. «Открыть каталог данных» — событие для окна (Process.Start в code-behind).
/// </summary>
public sealed partial class SupervisorTabViewModel : SettingsTabViewModel
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private SupervisorStatusResult? _status;
    private string _logText = string.Empty;

    public SupervisorTabViewModel(SupervisorClient client, IUiDispatcher dispatcher) : base("Супервизор", dispatcher)
    {
        _client = client;
        _dispatcher = dispatcher;
        CreateShutdownCommands(dispatcher);
        CreateStorageCommands(dispatcher);
        OpenDataDirCommand = new RharnessCommand(() =>
        {
            if (Status is { } status)
            {
                OpenFolderRequested?.Invoke(status.DataDir);
            }

            return Task.CompletedTask;
        }, () => Status is not null, dispatcher);
        OpenLogCommand = new RharnessCommand(() =>
        {
            if (Status?.LogPath is { } logPath)
            {
                OpenFolderRequested?.Invoke(logPath);
            }

            return Task.CompletedTask;
        }, () => Status?.LogPath is not null, dispatcher);
    }

    /// <summary>«Открыть каталог данных» / «Открыть лог»: путь — окну (code-behind: Process.Start, UseShellExecute).</summary>
    public event Action<string>? OpenFolderRequested;

    public SupervisorStatusResult? Status
    {
        get => _status;
        private set
        {
            if (Set(ref _status, value))
            {
                RaiseChanged(nameof(ModeText), nameof(PidText), nameof(VersionText), nameof(UptimeText), nameof(StartedText),
                    nameof(SessionsLiveText), nameof(DataDir), nameof(DbPath), nameof(HasStatus), nameof(HasLogFile));
                OpenDataDirCommand.RaiseCanExecuteChanged();
                OpenLogCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasStatus => Status is not null;

    public bool HasLogFile => Status?.LogPath is not null;

    /// <summary>«child · stdio» — индикатор титлбара (features 4.37): как запущен супервизор.</summary>
    public string ModeText => Status?.Mode == SupervisorMode.Standalone ? "standalone · адрес" : "child · stdio";

    public string PidText => Status is { } status ? "pid " + status.Pid : string.Empty;

    public string VersionText => Status?.Version ?? string.Empty;

    public string StartedText => Status is { } status ? Formatting.Time(status.StartedAt) : string.Empty;

    /// <summary>Аптайм на момент обновления: «1 ч 5 мин»; обновляется с каждым <see cref="RefreshAsync"/>.</summary>
    public string UptimeText => Status is { } status ? Formatting.Duration((int)Math.Min(status.UptimeMs, int.MaxValue)) : string.Empty;

    public string SessionsLiveText => Status is { } status ? Formatting.Count(status.SessionsLive, "живая сессия", "живые сессии", "живых сессий") : string.Empty;

    public string DataDir => Status?.DataDir ?? string.Empty;

    public string DbPath => Status?.DbPath ?? string.Empty;

    public string LogText
    {
        get => _logText;
        private set
        {
            if (Set(ref _logText, value))
            {
                OnPropertyChanged(nameof(IsLogEmpty));
            }
        }
    }

    public bool IsLogEmpty => LogText.Length == 0;

    public RharnessCommand OpenDataDirCommand { get; }

    public RharnessCommand OpenLogCommand { get; }

    public override async Task RefreshAsync()
    {
        Begin();
        await Task.WhenAll(RefreshStatusAsync(), RefreshStorageAsync()).ConfigureAwait(false);
        _dispatcher.Post(() => Busy(false));
    }

    private async Task RefreshStatusAsync()
    {
        try
        {
            var status = await _client.Lifecycle.StatusAsync().ConfigureAwait(false);
            var tail = await _client.Lifecycle.LogsTailAsync(200).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Status = status;
                LogText = string.Join(Environment.NewLine, tail.Lines);
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
    }
}
