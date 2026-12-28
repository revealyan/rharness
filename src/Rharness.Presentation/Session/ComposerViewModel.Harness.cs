using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Переключатель харнеса в композере (R0.11b, features 10.1): чип «Харнес» — каталог <c>harnesses/catalog</c>; установленные
/// выбираются, не установленные показаны серыми «не установлен → Установить» и по клику просят установку
/// (<see cref="HarnessInstallRequested"/> — оболочка открывает настройки, вкладку «Харнесы»). Смена харнеса меняет чип
/// «Аккаунт» (аккаунты только этого харнеса: <c>AccountInfo.harness</c>) и «Модель» (база харнеса, <c>defaults/get</c>, R0.8a).
/// Список моделей в чипе не строится — модель свободным текстом (features 10.1).
/// </summary>
public sealed partial class ComposerViewModel
{
    private IReadOnlyList<AccountInfo> _accounts = [];
    private IReadOnlyDictionary<string, HarnessDefault> _defaults = new Dictionary<string, HarnessDefault>();
    private bool _hasLaunchContext;

    /// <summary>Нажали серый «не установлен → Установить»: имя харнеса; установить — настройки, вкладка «Харнесы» (оболочка).</summary>
    public event Action<string>? HarnessInstallRequested;

    /// <summary>
    /// Что подставить в чипы черновика — присваивает Shell после Refresh: каталог, что установлено, аккаунты и база каждого
    /// харнеса. Старый супервизор без каталога — варианты из установленных. Предпочтительный харнес — первый установленный.
    /// </summary>
    public void SetLaunchContext(IReadOnlyList<CatalogEntry> catalog, IReadOnlyList<string> installed, IReadOnlyList<AccountInfo> accounts,
        IReadOnlyDictionary<string, HarnessDefault> defaults)
    {
        _accounts = accounts;
        _defaults = defaults;
        _hasLaunchContext = true;
        var names = catalog.Count > 0 ? catalog.Select(entry => entry.Name).ToArray() : installed.ToArray();
        var options = names.Select(name => Option(name, installed)).ToArray();
        var preferred = installed.FirstOrDefault(name => options.Any(option => string.Equals(option.Value, name, StringComparison.OrdinalIgnoreCase)));
        Harness.SetOptions(options, preferred);
        ApplyHarness();
    }

    private static ChipOption<string> Option(string name, IReadOnlyList<string> installed)
    {
        var isInstalled = installed.Contains(name, StringComparer.OrdinalIgnoreCase);
        return new ChipOption<string>(name, HarnessNames.Title(name), isInstalled, isInstalled ? null : "не установлен → Установить");
    }

    /// <summary>Аккаунты выбранного харнеса (предпочтение — база харнеса, иначе рабочий, иначе первый) и модель из базы.</summary>
    private void ApplyHarness()
    {
        if (!_hasLaunchContext)
        {
            return;
        }

        var harness = Harness.SelectedValue;
        var accounts = harness is null
            ? []
            : _accounts.Where(account => string.Equals(account.Harness, harness, StringComparison.OrdinalIgnoreCase)).ToArray();
        var defaults = harness is not null ? _defaults.GetValueOrDefault(harness) : null;
        var preferred = defaults?.AccountId is { } defaultId && accounts.Any(account => account.Id == defaultId)
            ? defaultId
            : (accounts.FirstOrDefault(account => account.Status == AccountStatus.Valid) ?? accounts.FirstOrDefault())?.Id;
        Account.SetOptions(accounts.Select(account => new ChipOption<string>(account.Id, account.Name)).ToArray(), preferred);
        Model.Value = defaults?.Model ?? string.Empty;
    }
}
