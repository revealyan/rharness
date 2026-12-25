using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>Инструмент окружения (features 3.1–3.3): имя · версия · путь · «что даёт»; не найден — подсказка установки.</summary>
public sealed class EnvToolViewModel : ViewModelBase
{
    private string? _version;
    private string? _path;
    private string? _installHint;
    private bool _found;

    public EnvToolViewModel(EnvTool tool)
    {
        Name = tool.Name;
        Purpose = tool.Purpose;
        Apply(tool);
    }

    public string Name { get; }

    /// <summary>«Что даёт» — текст супервизора («git — для диффов и worktree»).</summary>
    public string Purpose { get; }

    public bool Found
    {
        get => _found;
        private set => Set(ref _found, value);
    }

    public string? Version
    {
        get => _version;
        private set => Set(ref _version, value);
    }

    public string? Path
    {
        get => _path;
        private set => Set(ref _path, value);
    }

    public string? InstallHint
    {
        get => _installHint;
        private set => Set(ref _installHint, value);
    }

    public string StatusText => Found ? Version ?? "найден" : "не найден";

    /// <summary>«git · 2.53 · C:\git\git.exe» · «uv · не найден — winget install uv».</summary>
    public string Summary => Found
        ? string.Join(" · ", new[] { Name, Version, Path }.Where(part => !string.IsNullOrEmpty(part)).Select(part => part!))
        : Name + " · не найден" + (InstallHint is { } hint ? $" — {hint}" : string.Empty);

    public void Apply(EnvTool tool)
    {
        Found = tool.Found;
        Version = tool.Version;
        Path = tool.Path;
        InstallHint = tool.InstallHint;
        RaiseChanged(nameof(StatusText), nameof(Summary));
    }
}

/// <summary>Вкладка «Окружение» (features 3.1–3.3): <c>env/detect</c> — версия, путь, «что даёт», «как установить».</summary>
public sealed class EnvironmentTabViewModel : SettingsTabViewModel
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;

    public EnvironmentTabViewModel(SupervisorClient client, IUiDispatcher dispatcher) : base("Окружение", dispatcher)
    {
        _client = client;
        _dispatcher = dispatcher;
        DetectCommand = new RharnessCommand(DetectAsync, dispatcher: dispatcher);
    }

    public ObservableCollection<EnvToolViewModel> Tools { get; } = [];

    public int FoundCount => Tools.Count(tool => tool.Found);

    public string Summary => $"Найдено: {FoundCount} из {Tools.Count}";

    public RharnessCommand DetectCommand { get; }

    public override Task RefreshAsync() => DetectAsync();

    public async Task DetectAsync()
    {
        Begin();
        try
        {
            var result = await _client.Env.DetectAsync().ConfigureAwait(false);
            _dispatcher.Post(() => Apply(result.Tools));
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
        finally
        {
            _dispatcher.Post(() => Busy(false));
        }
    }

    private void Apply(EnvTool[] tools)
    {
        Tools.Clear();
        foreach (var tool in tools)
        {
            Tools.Add(new EnvToolViewModel(tool));
        }

        RaiseChanged(nameof(FoundCount), nameof(Summary));
    }
}
