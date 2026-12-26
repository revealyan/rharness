using System.Collections.ObjectModel;
using System.Windows.Input;
using Rharness.Client;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Вкладка «MCP» (features 4.32, 4.34): слева публичный реестр (поиск, «ещё», «Установить» — с формой значений, если пакет
/// ждёт секреты; McpTabViewModel.Registry.cs), справа «Мои серверы» (вкл/выкл, «Изменить», «Удалить», «Добавить вручную»;
/// McpTabViewModel.Servers.cs). При открытии — только <c>mcp/list</c>; реестр — по первому заходу на вкладку или запросу.
/// Ошибки реестра (-32040…-32042) — текстом.
/// </summary>
public sealed partial class McpTabViewModel : SettingsTabViewModel
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private string _search = string.Empty;
    private string? _nextCursor;
    private bool _isRegistryLoaded;
    private bool _isRegistryBusy;
    private string? _registryStatusText;
    private McpEditorViewModel? _editor;
    private McpSecretFormViewModel? _secretForm;

    public McpTabViewModel(SupervisorClient client, IUiDispatcher dispatcher) : base("MCP", dispatcher)
    {
        _client = client;
        _dispatcher = dispatcher;
        SearchCommand = new RharnessCommand(SearchRegistryAsync, () => !_isRegistryBusy, dispatcher);
        MoreCommand = new RharnessCommand(() => LoadRegistryAsync(more: true), () => HasMore && !_isRegistryBusy, dispatcher);
        AddManualCommand = new RharnessCommand(() =>
        {
            Editor = new McpEditorViewModel(null, CreateServerAsync, CloseEditor, _dispatcher);
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        InstallCommand = new ParameterCommand<McpRegistryItemViewModel>(item => _ = InstallAsync(item), item => !item.IsInstalling && !item.IsInstalled);
    }

    /// <summary>Строки публичного реестра — страницами по 30.</summary>
    public ObservableCollection<McpRegistryItemViewModel> Registry { get; } = [];

    /// <summary>Наш реестр серверов (<c>mcp/list</c>), значения — масками.</summary>
    public ObservableCollection<McpServerItemViewModel> Servers { get; } = [];

    public string Search
    {
        get => _search;
        set => Set(ref _search, value);
    }

    /// <summary>Есть следующая страница реестра (<c>nextCursor</c>).</summary>
    public bool HasMore => _nextCursor is not null;

    /// <summary>Реестр уже спрашивали: до этого — подсказка «найдите сервер», после — список или «ничего».</summary>
    public bool IsRegistryLoaded
    {
        get => _isRegistryLoaded;
        private set
        {
            if (Set(ref _isRegistryLoaded, value))
            {
                OnPropertyChanged(nameof(RegistryHintVisible));
            }
        }
    }

    public bool IsRegistryBusy
    {
        get => _isRegistryBusy;
        private set
        {
            if (Set(ref _isRegistryBusy, value))
            {
                SearchCommand.RaiseCanExecuteChanged();
                MoreCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool RegistryHintVisible => !IsRegistryLoaded && Registry.Count == 0;

    /// <summary>«Найдено: N серверов» · «ничего не нашлось» · текст ошибки поиска.</summary>
    public string? RegistryStatusText
    {
        get => _registryStatusText;
        private set => Set(ref _registryStatusText, value);
    }

    public bool HasServers => Servers.Count > 0;

    public const string NoteText = "Включённые серверы попадают в --mcp-config новых сессий; значения env и headers — секреты (хранит супервизор, в ответах маски).";

    public McpEditorViewModel? Editor
    {
        get => _editor;
        private set
        {
            if (Set(ref _editor, value))
            {
                OnPropertyChanged(nameof(IsEditing));
            }
        }
    }

    public bool IsEditing => Editor is not null;

    public McpSecretFormViewModel? SecretForm
    {
        get => _secretForm;
        private set
        {
            if (Set(ref _secretForm, value))
            {
                OnPropertyChanged(nameof(IsSecretFormOpen));
            }
        }
    }

    public bool IsSecretFormOpen => SecretForm is not null;

    public RharnessCommand SearchCommand { get; }

    public RharnessCommand MoreCommand { get; }

    public RharnessCommand AddManualCommand { get; }

    /// <summary>«Установить» в строке реестра (параметр — строка).</summary>
    public ParameterCommand<McpRegistryItemViewModel> InstallCommand { get; }

    /// <summary>При открытии — только наш реестр серверов; публичный реестр — по заходу на вкладку (<see cref="EnsureRegistryAsync"/>).</summary>
    public override async Task RefreshAsync()
    {
        Begin();
        try
        {
            var listed = await _client.Mcp.ListAsync().ConfigureAwait(false);
            _dispatcher.Post(() => ApplyServers(listed.Servers));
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

    /// <summary>Первый заход на вкладку — популярное из реестра (кэш супервизора 5 минут); повторно — ничего.</summary>
    public Task EnsureRegistryAsync() => IsRegistryLoaded || IsRegistryBusy ? Task.CompletedTask : SearchRegistryAsync();

    private void CloseEditor() => Editor = null;
}
