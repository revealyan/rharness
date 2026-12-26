using Rharness.Client;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// R0.8d — блок «База по умолчанию» (кадр v2 «12 · Настройки», секция «По умолчанию»; features 4.6): два селекта — аккаунт и
/// модель, обе записи уходят <c>defaults/set</c>. Выбор аккаунта сбрасывает модель (чужая модель не приживётся) и подгружает
/// модели провайдера, если их ещё не спрашивали; «по умолчанию» в списке моделей — явная пустая модель (харнес решает сам).
/// Сброс выделения из UI (null) базу не трогает — выделение возвращается.
/// </summary>
public sealed partial class AccountsTabViewModel
{
    private static readonly ChipOption<string?> NoModel = new(null, "по умолчанию");

    private ChipOption<AccountItemViewModel>? _selectedDefaultAccount;
    private ChipOption<string?> _selectedDefaultModel = NoModel;

    /// <summary>Аккаунты харнеса каталога — пункты селекта «Аккаунт».</summary>
    public IReadOnlyList<ChipOption<AccountItemViewModel>> DefaultAccountOptions { get; private set; } = [];

    /// <summary>«по умолчанию» + модели выбранного аккаунта (весь список провайдера, без «известных/других»).</summary>
    public IReadOnlyList<ChipOption<string?>> DefaultModelOptions { get; private set; } = [NoModel];

    public ChipOption<AccountItemViewModel>? SelectedDefaultAccount
    {
        get => _selectedDefaultAccount;
        set
        {
            if (value is null || Equals(value, _selectedDefaultAccount))
            {
                OnPropertyChanged();
                return;
            }

            _selectedDefaultAccount = value;
            OnPropertyChanged();
            _ = SetDefaultAccountAsync(value.Value);
        }
    }

    public ChipOption<string?> SelectedDefaultModel
    {
        get => _selectedDefaultModel;
        set
        {
            if (value is null || Equals(value, _selectedDefaultModel))
            {
                OnPropertyChanged();
                return;
            }

            _selectedDefaultModel = value;
            OnPropertyChanged();
            if (_selectedDefaultAccount is { } account)
            {
                _ = SetDefaultAsync(account.Value, value.Value);
            }
        }
    }

    /// <summary>База задана — показываем «Сбросить».</summary>
    public bool HasDefaults => _selectedDefaultAccount is not null;

    public RharnessCommand ResetDefaultsCommand { get; private set; } = null!; // в конструкторе вкладки

    /// <summary>Новый аккаунт базы: модель сбрасывается, модели провайдера подгружаются (если можно спросить).</summary>
    private async Task SetDefaultAccountAsync(AccountItemViewModel item)
    {
        await SetDefaultAsync(item, null).ConfigureAwait(false);
        if (item.CanListModels && !item.Models.HasModels)
        {
            await LoadModelsAsync(item, refresh: false).ConfigureAwait(false);
        }

        _dispatcher.Post(UpdateDefaultOptions);
    }

    /// <summary>«Сбросить» — убрать базу харнеса (оба поля null): новая сессия снова без подстановки.</summary>
    private async Task ResetDefaultsAsync()
    {
        if (Catalog.FirstOrDefault()?.Name is not { } harness)
        {
            return;
        }

        try
        {
            var saved = await _client.Defaults.SetAsync(new HarnessDefault(harness, null, null)).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                _defaults[harness] = saved;
                UpdateDefaultMarks();
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
    }

    /// <summary>Базовый аккаунт без списка моделей — спросить провайдера один раз за открытие настроек (кэш супервизора 10 минут).</summary>
    private void EnsureDefaultModelsAsync()
    {
        var harness = Catalog.FirstOrDefault()?.Name;
        if (harness is null || !_defaults.TryGetValue(harness, out var defaults) || defaults.AccountId is not { } accountId)
        {
            return;
        }

        var item = Accounts.FirstOrDefault(candidate => candidate.Id == accountId);
        if (item is not null && item.CanListModels && !item.Models.HasModels)
        {
            _ = LoadModelsThenOptionsAsync(item);
        }
    }

    private async Task LoadModelsThenOptionsAsync(AccountItemViewModel item)
    {
        await LoadModelsAsync(item, refresh: false).ConfigureAwait(false);
        _dispatcher.Post(UpdateDefaultOptions);
    }

    /// <summary>Пересобирает селекты по карточкам и базе: аккаунты харнеса; модели — базового аккаунта, явная модель базы — даже если её нет в списке.</summary>
    private void UpdateDefaultOptions()
    {
        var harness = Catalog.FirstOrDefault()?.Name ?? "claude";
        var accounts = Accounts.Where(item => item.Harness == harness).ToList();
        DefaultAccountOptions = accounts.Select(item => new ChipOption<AccountItemViewModel>(item, item.Name)).ToArray();
        OnPropertyChanged(nameof(DefaultAccountOptions));

        var current = _defaults.TryGetValue(harness, out var defaults) ? defaults : null;
        var account = accounts.FirstOrDefault(item => item.Id == current?.AccountId);
        _selectedDefaultAccount = account is null ? null : DefaultAccountOptions.First(option => ReferenceEquals(option.Value, account));
        OnPropertyChanged(nameof(SelectedDefaultAccount));

        var options = new List<ChipOption<string?>> { NoModel };
        if (account is { } owner)
        {
            options.AddRange(owner.Models.All.Select(model => new ChipOption<string?>(model.Id, model.Title)));
        }

        if (current?.Model is { } modelId && options.All(option => option.Value != modelId))
        {
            options.Add(new ChipOption<string?>(modelId, modelId));
        }

        DefaultModelOptions = options;
        OnPropertyChanged(nameof(DefaultModelOptions));
        _selectedDefaultModel = options.FirstOrDefault(option => option.Value == current?.Model) ?? NoModel;
        OnPropertyChanged(nameof(SelectedDefaultModel));
        OnPropertyChanged(nameof(HasDefaults));
    }
}
