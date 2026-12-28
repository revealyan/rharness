using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Вкладка «Аккаунты» (features 1.1–1.5): список с «Проверить», «Установить харнес»; «Обнаружить» и обновление — в
/// AccountsTabViewModel.Detect; «Войти» — в AccountsTabViewModel.Login.
/// </summary>
public sealed partial class AccountsTabViewModel : SettingsTabViewModel
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private string _statusText = string.Empty;

    public AccountsTabViewModel(SupervisorClient client, IUiDispatcher dispatcher) : base("Аккаунты", dispatcher)
    {
        _client = client;
        _dispatcher = dispatcher;
        DetectCommand = new RharnessCommand(DetectAsync, dispatcher: dispatcher);
        ValidateAllCommand = new RharnessCommand(ValidateAllAsync, dispatcher: dispatcher);
        LoginCommand = new RharnessCommand(LoginAsync, () => !IsLoggingIn, dispatcher);
        NewAccountCommand = new RharnessCommand(() =>
        {
            Editor = new AccountEditorViewModel(null, CreateAsync, () => Editor = null, dispatcher);
            Editor.SetHarnesses(Catalog.Select(entry => entry.Name).ToArray(), Catalog.FirstOrDefault()?.Name); // выбор харнеса — каталог (R0.11b)
            return Task.CompletedTask;
        }, () => SupportsKeyAccounts, dispatcher);
        ResetDefaultsCommand = new RharnessCommand(ResetDefaultsAsync, dispatcher: dispatcher);
    }

    public ObservableCollection<AccountItemViewModel> Accounts { get; } = [];

    /// <summary>«Найдено: 2 аккаунта» · «Аккаунты не найдены — не залогинен → Войти».</summary>
    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public RharnessCommand DetectCommand { get; }

    public RharnessCommand ValidateAllCommand { get; }

    public RharnessCommand LoginCommand { get; }

    /// <summary>«Харнес не установлен → Установить» рядом с аккаунтом — Settings переключает на вкладку харнесов.</summary>
    public event Action<string>? HarnessInstallRequested;

    /// <summary>Сливает найденное со списком: новые карточки, обновление известных, уход исчезнувших.</summary>
    private void Apply(IEnumerable<AccountInfo> found, HashSet<string> installed, IReadOnlyList<CatalogEntry> catalog)
    {
        Catalog = catalog;
        _installed = installed;
        var all = found.ToList();
        foreach (var gone in Accounts.Where(item => all.All(account => account.Id != item.Id)).ToList())
        {
            Accounts.Remove(gone);
        }

        foreach (var info in all)
        {
            var item = Accounts.FirstOrDefault(candidate => candidate.Id == info.Id);
            if (item is null)
            {
                item = new AccountItemViewModel(info, this);
                Accounts.Add(item);
            }
            else
            {
                item.Apply(info);
            }

            item.HarnessInstalled = installed.Contains(item.Harness);
        }

        UpdateDefaultMarks();
        EnsureDefaultModelsAsync();
        RaiseChanged();
    }

    /// <summary>Проверка HTTP-тычкой (feature 1.5): статус, пояснение, время — в карточке.</summary>
    public async Task ValidateAsync(AccountItemViewModel item)
    {
        try
        {
            var validation = await _client.Accounts.ValidateAsync(item.Id).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                item.Apply(validation);
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                item.Fail(e);
                RaiseChanged();
            });
        }
    }

    public async Task ValidateAllAsync()
    {
        foreach (var item in Accounts.ToList())
        {
            await ValidateAsync(item).ConfigureAwait(false);
        }
    }

    internal void RequestHarnessInstall(string harness) => HarnessInstallRequested?.Invoke(harness);
}
