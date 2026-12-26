namespace Rharness.Presentation.Settings;

/// <summary>
/// R0.8d — раскрытие моделей в карточке аккаунта (кадр v2 «12 · Настройки — Аккаунты и модели»): «модели ▾» под
/// статусом разворачивает список (<see cref="AccountModelsView"/>), сводка строки — одной подписью. Список моделей
/// доступен только там, где у супервизора есть ключ (apiKey или env) — native OAuth ключа не даёт.
/// </summary>
public sealed partial class AccountItemViewModel
{
    private bool _areModelsOpen;

    /// <summary>У супервизора есть ключ этого аккаунта (apiKey или env) — модели провайдера можно спросить; native OAuth — нет.</summary>
    public bool CanListModels => Kind == Protocol.AccountKind.ApiKey || Source == Protocol.AccountSource.Env;

    /// <summary>Разворачивает / сворачивает блок моделей; первый раз — загружает список, если его ещё нет.</summary>
    public RharnessCommand ToggleModelsCommand { get; private set; }

    /// <summary>Блок моделей под карточкой раскрыт; состояние живёт на карточке (при обновлении списка не теряется).</summary>
    public bool AreModelsOpen
    {
        get => _areModelsOpen;
        set
        {
            if (Set(ref _areModelsOpen, value))
            {
                OnPropertyChanged(nameof(ModelsToggleText));
            }
        }
    }

    /// <summary>«модели ▾» · «скрыть модели ▴»; после загрузки — с количеством: «модели (12) ▾».</summary>
    public string ModelsToggleText => (AreModelsOpen ? "скрыть модели" : "модели")
        + (!AreModelsOpen && Models.HasModels ? $" ({Models.All.Count})" : string.Empty);

    /// <summary>Сводка строки: «claude · API-ключ · Z.ai · база» — одна подпись под именем (как в v2).</summary>
    public string SummaryText
    {
        get
        {
            var parts = new List<string> { Harness, KindText };
            if (ProviderText.Length > 0)
            {
                parts.Add(ProviderText);
            }

            if (IsDefault)
            {
                parts.Add("база");
            }

            return string.Join(" · ", parts);
        }
    }
}
