using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>Контекст запуска черновика (R0.8a): установленные харнесы, аккаунты и база харнесов (features 4.6) — присваивает App после Refresh.</summary>
public sealed partial class ShellViewModel
{
    private IReadOnlyDictionary<string, HarnessDefault> _defaults = new Dictionary<string, HarnessDefault>();
    private IReadOnlyList<CatalogEntry> _catalog = [];

    /// <summary>В черновике нажали серый «не установлен → Установить» (R0.11b): имя харнеса — оболочка открывает настройки, вкладку «Харнесы», и ставит.</summary>
    public event Action<string>? HarnessInstallRequested;

    /// <summary>
    /// Что подставить в чипы черновика: каталог харнесов (R0.11b — серые «не установлен → Установить»), установленные харнесы,
    /// известные аккаунты и база харнесов (features 4.6, R0.8a) — присваивает App после Refresh.
    /// </summary>
    public void SetLaunchContext(IReadOnlyList<string> installedHarnesses, IReadOnlyList<AccountInfo> accounts, IReadOnlyDictionary<string, HarnessDefault>? defaults,
        IReadOnlyList<CatalogEntry>? catalog = null)
    {
        _installedHarnesses = installedHarnesses;
        _accounts = accounts;
        _defaults = defaults ?? new Dictionary<string, HarnessDefault>();
        _catalog = catalog ?? [];
        Import.Harness = _installedHarnesses.FirstOrDefault() ?? "claude"; // диалог импорта читает родное хранилище этого харнеса (R0.4)
        foreach (var draft in Sessions.Where(session => session.IsDraft))
        {
            draft.Composer.SetLaunchContext(_catalog, _installedHarnesses, _accounts, _defaults); // открытый черновик: варианты и серые — по факту (R0.11b), выбор сохранён
        }

        RebuildHarnessFilters();
        OnPropertyChanged(nameof(LaunchDefaultsText));
    }

    /// <summary>База первого харнеса для «Новая сессия»: «База: Мой Z.ai · glm-4.6» · «База: Мой Z.ai» · «База не задана — аккаунт и модель харнеса по умолчанию».</summary>
    public string LaunchDefaultsText
    {
        get
        {
            var harness = _installedHarnesses.FirstOrDefault() ?? _accounts.FirstOrDefault()?.Harness;
            if (harness is null || !_defaults.TryGetValue(harness, out var defaults) || defaults.AccountId is not { } accountId)
            {
                return "База не задана — аккаунт и модель харнеса по умолчанию";
            }

            var name = _accounts.FirstOrDefault(account => account.Id == accountId)?.Name ?? accountId;
            return "База: " + name + (defaults.Model is { } model ? " · " + model : string.Empty);
        }
    }
}
