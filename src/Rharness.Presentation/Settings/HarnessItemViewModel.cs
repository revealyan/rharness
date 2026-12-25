using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Строка каталога харнесов (features 2.1, 2.2): название, закреплённая версия, статус установки. «Установить»
/// с прогрессом и ошибки — в HarnessItemViewModel.Install.
/// </summary>
public sealed partial class HarnessItemViewModel : ViewModelBase
{
    private HarnessState _state = HarnessState.NotInstalled;
    private string? _installedVersion;
    private string? _path;
    private string[] _capabilities = [];

    public HarnessItemViewModel(CatalogEntry entry, HarnessesTabViewModel tab)
    {
        Name = entry.Name;
        Title = entry.Title;
        CatalogVersion = entry.Version;
        SizeBytes = entry.SizeBytes;
        InstallCommand = new RharnessCommand(() => tab.InstallAsync(this), () => CanInstall, tab.Dispatcher);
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

    public RharnessCommand InstallCommand { get; }

    public void Apply(HarnessStatus status)
    {
        State = status.State;
        InstalledVersion = status.InstalledVersion;
        Path = status.Path;
        Capabilities = status.Capabilities;
    }
}
