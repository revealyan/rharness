using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>Контекст запуска черновика (R0.8a): установленные харнесы, аккаунты и база харнесов (features 4.6) — присваивает App после Refresh.</summary>
public sealed partial class ShellViewModel
{
    private IReadOnlyDictionary<string, HarnessDefault> _defaults = new Dictionary<string, HarnessDefault>();

    /// <summary>
    /// Что подставить в чипы черновика: установленные харнесы, известные аккаунты и база харнесов (features 4.6, R0.8a) —
    /// присваивает App после Refresh.
    /// </summary>
    public void SetLaunchContext(IReadOnlyList<string> installedHarnesses, IReadOnlyList<AccountInfo> accounts, IReadOnlyDictionary<string, HarnessDefault>? defaults)
    {
        _installedHarnesses = installedHarnesses;
        _accounts = accounts;
        _defaults = defaults ?? new Dictionary<string, HarnessDefault>();
        Import.Harness = _installedHarnesses.FirstOrDefault() ?? "claude"; // диалог импорта читает родное хранилище этого харнеса (R0.4)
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
