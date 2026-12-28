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
    private string? _appliedHarness;

    /// <summary>Нажали серый «не установлен → Установить»: имя харнеса; установить — настройки, вкладка «Харнесы» (оболочка).</summary>
    public event Action<string>? HarnessInstallRequested;

    /// <summary>
    /// Что подставить в чипы черновика — присваивает Shell после Refresh: каталог, что установлено, аккаунты и база каждого
    /// харнеса. Варианты — каталог и ещё установленные, которых в нём нет (старый супервизор без каталога — только
    /// установленные). Выбранный харнес сохраняется, если остался в списке (перечитывание после установки харнеса не сбрасывает
    /// выбор), иначе — первый установленный.
    /// </summary>
    public void SetLaunchContext(IReadOnlyList<CatalogEntry> catalog, IReadOnlyList<string> installed, IReadOnlyList<AccountInfo> accounts,
        IReadOnlyDictionary<string, HarnessDefault> defaults)
    {
        _accounts = accounts;
        _defaults = defaults;
        _hasLaunchContext = true;
        var names = catalog.Select(entry => entry.Name).Concat(installed).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var options = names.Select(name => Option(name, installed)).ToArray();
        var current = Harness.SelectedValue;
        var preferred = current is not null && options.Any(option => string.Equals(option.Value, current, StringComparison.OrdinalIgnoreCase))
            ? current
            : installed.FirstOrDefault(name => options.Any(option => string.Equals(option.Value, name, StringComparison.OrdinalIgnoreCase)));
        Harness.SetOptions(options, preferred);
        ApplyHarness();
    }

    private static ChipOption<string> Option(string name, IReadOnlyList<string> installed)
    {
        var isInstalled = installed.Contains(name, StringComparer.OrdinalIgnoreCase);
        return new ChipOption<string>(name, HarnessNames.Title(name), isInstalled, isInstalled ? null : "не установлен → Установить");
    }

    /// <summary>Аккаунты выбранного харнеса и модель из его базы. Харнес сменился — аккаунт и модель подставляются заново
    /// (предпочтение — база харнеса, иначе рабочий, иначе первый); тот же харнес (перечитали контекст после установки) —
    /// выбор человека в «Аккаунте» и вписанная модель сохраняются.</summary>
    private void ApplyHarness()
    {
        if (!_hasLaunchContext)
        {
            return;
        }

        var harness = Harness.SelectedValue;
        var changed = !string.Equals(harness, _appliedHarness, StringComparison.OrdinalIgnoreCase);
        var accounts = harness is null
            ? []
            : _accounts.Where(account => string.Equals(account.Harness, harness, StringComparison.OrdinalIgnoreCase)).ToArray();
        var defaults = harness is not null ? _defaults.GetValueOrDefault(harness) : null;
        var current = Account.SelectedValue;
        var keep = !changed && current is not null && accounts.Any(account => account.Id == current);
        var preferred = keep
            ? current
            : defaults?.AccountId is { } defaultId && accounts.Any(account => account.Id == defaultId)
                ? defaultId
                : (accounts.FirstOrDefault(account => account.Status == AccountStatus.Valid) ?? accounts.FirstOrDefault())?.Id;
        Account.SetOptions(accounts.Select(account => new ChipOption<string>(account.Id, account.Name)).ToArray(), preferred);
        if (changed)
        {
            Model.Value = defaults?.Model ?? string.Empty;
        }

        _appliedHarness = harness;
    }
}
