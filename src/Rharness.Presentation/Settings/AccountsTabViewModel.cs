using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Вкладка «Аккаунты» (features 1.1–1.5): «Обнаружить» (<c>accounts/detect</c> по каждому харнесу каталога + какие
/// харнесы установлены), «Проверить» (<c>accounts/validate</c>), «Войти» — в AccountsTabViewModel.Login.
/// Файлы: тело (это) · AccountsTabViewModel.Login (родной вход и его окончание).
/// </summary>
public sealed partial class AccountsTabViewModel : SettingsTabViewModel
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private string _statusText = string.Empty;

    public AccountsTabViewModel(SupervisorClient client, IUiDispatcher dispatcher) : base("Аккаунты")
    {
        _client = client;
        _dispatcher = dispatcher;
        DetectCommand = new RharnessCommand(DetectAsync);
        ValidateAllCommand = new RharnessCommand(ValidateAllAsync);
        LoginCommand = new RharnessCommand(LoginAsync, () => !IsLoggingIn);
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

    /// <summary>При открытии — что супервизор знает сейчас (<c>accounts/list</c>, кэш); «Обнаружить» — отдельная кнопка.</summary>
    public override async Task RefreshAsync()
    {
        Busy(true);
        Error = null;
        try
        {
            var status = await _client.Harnesses.StatusAsync().ConfigureAwait(false);
            var listed = await _client.Accounts.ListAsync().ConfigureAwait(false);
            var installed = Installed(status);
            var catalog = await _client.Harnesses.CatalogAsync().ConfigureAwait(false);
            _dispatcher.Post(() => Apply(listed.Accounts, installed, catalog.Harnesses));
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

    /// <summary>Обнаружить на этом компьютере (feature 1.2): родные конфиги и env — сейчас.</summary>
    public async Task DetectAsync()
    {
        Busy(true);
        Error = null;
        try
        {
            var catalog = await _client.Harnesses.CatalogAsync().ConfigureAwait(false);
            var status = await _client.Harnesses.StatusAsync().ConfigureAwait(false);
            var installed = Installed(status);
            var found = new List<AccountInfo>();
            foreach (var entry in catalog.Harnesses)
            {
                found.AddRange((await _client.Accounts.DetectAsync(entry.Name).ConfigureAwait(false)).Accounts);
            }

            _dispatcher.Post(() => Apply(found, installed, catalog.Harnesses));
            _dispatcher.Post(() => StatusText = found.Count == 0
                ? "Аккаунты не найдены — не залогинен → Войти"
                : "Найдено: " + Formatting.Count(found.Count, "аккаунт", "аккаунта", "аккаунтов"));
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

    private static HashSet<string> Installed(HarnessesStatusResult status) =>
        status.Harnesses.Where(harness => harness.State is HarnessState.Installed or HarnessState.InstalledOutdated)
            .Select(harness => harness.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private void Apply(IEnumerable<AccountInfo> found, HashSet<string> installed, IReadOnlyList<CatalogEntry> catalog)
    {
        Catalog = catalog;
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
