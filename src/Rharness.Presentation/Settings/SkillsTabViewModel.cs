using System.Collections.ObjectModel;
using System.Windows.Input;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Вкладка «Навыки» (features 4.35): индекс (skills.sh по умолчанию) — поиск, «Установить» (<c>skills/install</c> по id);
/// «Мои» (<c>skills/list</c>) — вкл/выкл (<c>skills/toggle</c>: включённый лежит распакованным и подаётся сессиям через
/// <c>--add-dir</c>), «Удалить». При открытии — только свой список; индекс — по заходу на вкладку или запросу.
/// </summary>
public sealed partial class SkillsTabViewModel : SettingsTabViewModel
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private string _search = string.Empty;
    private bool _isRegistryLoaded;
    private bool _isRegistryBusy;
    private string? _registryStatusText;

    public SkillsTabViewModel(SupervisorClient client, IUiDispatcher dispatcher) : base("Навыки", dispatcher)
    {
        _client = client;
        _dispatcher = dispatcher;
        SearchCommand = new RharnessCommand(SearchRegistryAsync, () => !_isRegistryBusy, dispatcher);
        InstallCommand = new ParameterCommand<SkillRegistryItemViewModel>(item => _ = InstallAsync(item), item => !item.IsInstalling && !item.IsInstalled);
    }

    public ObservableCollection<SkillRegistryItemViewModel> Registry { get; } = [];

    public ObservableCollection<SkillItemViewModel> Skills { get; } = [];

    public string Search
    {
        get => _search;
        set => Set(ref _search, value);
    }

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
            }
        }
    }

    public bool RegistryHintVisible => !IsRegistryLoaded && Registry.Count == 0;

    public string? RegistryStatusText
    {
        get => _registryStatusText;
        private set => Set(ref _registryStatusText, value);
    }

    public bool HasSkills => Skills.Count > 0;

    public const string NoteText = "Включённые навыки подаются сессиям каталогом --add-dir (не трогаем ~/.claude); выключенный остаётся архивом.";

    public RharnessCommand SearchCommand { get; }

    public ParameterCommand<SkillRegistryItemViewModel> InstallCommand { get; }

    public override async Task RefreshAsync()
    {
        Begin();
        try
        {
            var listed = await _client.Skills.ListAsync().ConfigureAwait(false);
            _dispatcher.Post(() => ApplySkills(listed.Skills));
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

    /// <summary>Индекс по запросу (пусто — популярное); ошибка — в статус индекса.</summary>
    public async Task SearchRegistryAsync()
    {
        IsRegistryBusy = true;
        var query = Search.Trim();
        try
        {
            var entries = await _client.Skills.RegistryAsync(query.Length > 0 ? query : null).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Registry.Clear();
                foreach (var entry in entries)
                {
                    Registry.Add(new SkillRegistryItemViewModel(entry, InstallCommand));
                }

                IsRegistryLoaded = true;
                RegistryStatusText = Registry.Count == 0
                    ? "Ничего не нашлось" + (query.Length > 0 ? $" по запросу «{query}»" : string.Empty)
                    : "Найдено: " + Formatting.Count(Registry.Count, "навык", "навыка", "навыков") + (query.Length > 0 ? $" по запросу «{query}»" : " · популярное");
                UpdateInstalled();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                IsRegistryLoaded = true;
                RegistryStatusText = "Индекс недоступен: " + ErrorText.Describe(e);
            });
        }
        finally
        {
            _dispatcher.Post(() => IsRegistryBusy = false);
        }
    }

    /// <summary>Первый заход на вкладку — популярное из индекса; повторно — ничего.</summary>
    public Task EnsureRegistryAsync() => IsRegistryLoaded || IsRegistryBusy ? Task.CompletedTask : SearchRegistryAsync();
}
