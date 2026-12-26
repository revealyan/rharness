using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// R0.8a — база харнеса (features 4.6) и модели провайдера на вкладке «Аккаунты»: <c>defaults/get|set</c>, отметки
/// «база» на карточках, подпись базы, <c>accounts/models</c>. Форма и удаление — AccountsTabViewModel.KeyAccounts.cs.
/// </summary>
public sealed partial class AccountsTabViewModel
{
    /// <summary>«База для claude: Мой Z.ai · glm-4.6» · «База для claude: Мой Z.ai» · «База для claude не задана».</summary>
    public string DefaultsText
    {
        get
        {
            var harness = Catalog.FirstOrDefault()?.Name;
            if (harness is null)
            {
                return string.Empty;
            }

            if (!_defaults.TryGetValue(harness, out var defaults) || defaults.AccountId is not { } accountId)
            {
                return $"База для {harness} не задана";
            }

            var name = Accounts.FirstOrDefault(item => item.Id == accountId)?.Name ?? accountId;
            return $"База для {harness}: {name}" + (defaults.Model is { } model ? " · " + model : string.Empty);
        }
    }

    /// <summary>База харнеса: аккаунт + модель (явная, выбранная в списке или прежняя база этого же аккаунта).</summary>
    public async Task SetDefaultAsync(AccountItemViewModel item, string? modelId)
    {
        Error = null;
        modelId ??= item.Models.SelectedId ?? (_defaults.TryGetValue(item.Harness, out var current) && current.AccountId == item.Id ? current.Model : null);
        try
        {
            var saved = await _client.Defaults.SetAsync(new HarnessDefault(item.Harness, item.Id, modelId)).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                _defaults[item.Harness] = saved;
                UpdateDefaultMarks();
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
    }

    public Task SelectModelAsync(AccountItemViewModel item, ModelItemViewModel model) => SetDefaultAsync(item, model.Id);

    /// <summary>База по харнесам каталога; старый супервизор без <c>defaults/*</c> — без базы, не ошибка.</summary>
    private async Task LoadDefaultsAsync(IReadOnlyList<CatalogEntry> catalog)
    {
        foreach (var entry in catalog)
        {
            try
            {
                _defaults[entry.Name] = await _client.Defaults.GetAsync(entry.Name).ConfigureAwait(false);
            }
            catch (Exception e) when (e is RpcException or InvalidOperationException)
            {
                // NOT_SUPPORTED / неизвестный харнес — база не задана
            }
        }

        _dispatcher.Post(() =>
        {
            UpdateDefaultMarks();
            OnPropertyChanged(nameof(DefaultsText));
        });
    }

    private void UpdateDefaultMarks()
    {
        foreach (var item in Accounts)
        {
            var isDefault = _defaults.TryGetValue(item.Harness, out var defaults) && defaults.AccountId == item.Id;
            item.IsDefault = isDefault;
            item.Models.SelectedId = isDefault ? _defaults[item.Harness].Model : null;
        }

        OnPropertyChanged(nameof(DefaultsText));
        UpdateDefaultOptions();
    }

    private void Upsert(AccountInfo info)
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

        item.HarnessInstalled = item.HarnessInstalled || IsInstalled(item.Harness);
        UpdateDefaultMarks();
    }

    private bool IsInstalled(string harness) => _installed.Contains(harness);

    private void CloseEditor() => Editor = null;
}
