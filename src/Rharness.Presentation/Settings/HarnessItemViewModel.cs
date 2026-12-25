using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Строка каталога харнесов (features 2.1, 2.2): название, закреплённая версия, статус установки, «Установить»
/// с прогрессом. Прогресс 0→100 по фазам (? решение дочки: загрузка 0–89 % по байтам, проверка 90, распаковка 95,
/// приватная среда 99, готово 100; размер неизвестен — только фаза); <c>message</c> уведомления и текст ошибки
/// установки (сеть, зеркало, checksum) — как есть.
/// </summary>
public sealed class HarnessItemViewModel : ViewModelBase
{
    private HarnessState _state = HarnessState.NotInstalled;
    private string? _installedVersion;
    private string? _path;
    private string[] _capabilities = [];
    private bool _isInstalling;
    private int? _progressPercent;
    private string _phaseText = string.Empty;
    private string? _progressMessage;
    private string? _error;

    public HarnessItemViewModel(CatalogEntry entry, HarnessesTabViewModel tab)
    {
        Name = entry.Name;
        Title = entry.Title;
        CatalogVersion = entry.Version;
        SizeBytes = entry.SizeBytes;
        InstallCommand = new RharnessCommand(() => tab.InstallAsync(this), () => CanInstall);
    }

    public string Name { get; }

    public string Title { get; }

    /// <summary>Версия в нашем каталоге (закреплена, АДР-005).</summary>
    public string CatalogVersion { get; }

    public long? SizeBytes { get; }

    public string SizeText => Formatting.Bytes(SizeBytes);

    public string? InstalledVersion
    {
        get => _installedVersion;
        private set => Set(ref _installedVersion, value);
    }

    public string? Path
    {
        get => _path;
        private set => Set(ref _path, value);
    }

    public string[] Capabilities
    {
        get => _capabilities;
        private set => Set(ref _capabilities, value);
    }

    public HarnessState State
    {
        get => _state;
        private set
        {
            if (Set(ref _state, value))
            {
                RaiseChanged(nameof(StateText), nameof(CanInstall));
                InstallCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>«не установлен» · «установлен · 2.1.354» · «устарел · 2.1.229 → 2.1.354».</summary>
    public string StateText => State switch
    {
        HarnessState.Installed => "установлен · " + InstalledVersion,
        HarnessState.InstalledOutdated => $"устарел · {InstalledVersion} → {CatalogVersion}",
        _ => "не установлен",
    };

    public bool IsInstalling
    {
        get => _isInstalling;
        private set
        {
            if (Set(ref _isInstalling, value))
            {
                OnPropertyChanged(nameof(CanInstall));
                InstallCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public int? ProgressPercent
    {
        get => _progressPercent;
        private set
        {
            if (Set(ref _progressPercent, value))
            {
                OnPropertyChanged(nameof(ProgressText));
            }
        }
    }

    public string PhaseText
    {
        get => _phaseText;
        private set
        {
            if (Set(ref _phaseText, value))
            {
                OnPropertyChanged(nameof(ProgressText));
            }
        }
    }

    public string? ProgressMessage
    {
        get => _progressMessage;
        private set => Set(ref _progressMessage, value);
    }

    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    public bool CanInstall => !IsInstalling && State != HarnessState.Installed;

    public RharnessCommand InstallCommand { get; }

    /// <summary>«загрузка · 45%» · «распаковка».</summary>
    public string ProgressText => ProgressPercent is { } percent ? $"{PhaseText} · {percent}%" : PhaseText;

    public void Apply(HarnessStatus status)
    {
        State = status.State;
        InstalledVersion = status.InstalledVersion;
        Path = status.Path;
        Capabilities = status.Capabilities;
    }

    internal void BeginInstall()
    {
        IsInstalling = true;
        Error = null;
        ProgressPercent = 0;
        PhaseText = "подготовка";
        ProgressMessage = null;
    }

    internal void Report(InstallProgressNotification notification)
    {
        ProgressPercent = notification.Phase switch
        {
            InstallPhase.Download => notification.ReceivedBytes is { } received && notification.TotalBytes is { } total && total > 0
                ? (int)Math.Clamp((double)received / total * 90, 0, 89)
                : null,
            InstallPhase.Verify => 90,
            InstallPhase.Unpack => 95,
            _ => 99,
        };
        PhaseText = notification.Phase switch
        {
            InstallPhase.Download => "загрузка",
            InstallPhase.Verify => "проверка",
            InstallPhase.Unpack => "распаковка",
            _ => "среда выполнения",
        };
        ProgressMessage = notification.Message;
    }

    internal void Complete(HarnessStatus status)
    {
        Apply(status);
        IsInstalling = false;
        ProgressPercent = 100;
        PhaseText = "готово";
        ProgressMessage = null;
    }

    internal void Fail(Exception error)
    {
        Error = ErrorText.Describe(error);
        IsInstalling = false;
        ProgressPercent = null;
        PhaseText = string.Empty;
    }
}
