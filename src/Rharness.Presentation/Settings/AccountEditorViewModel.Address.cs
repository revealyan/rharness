namespace Rharness.Presentation.Settings;

/// <summary>Свой base URL аккаунта (features 4.2): спрятан за «изменить адрес», большинству нужен стандартный.</summary>
public sealed partial class AccountEditorViewModel
{
    /// <summary>Свой base URL спрятан за «изменить адрес»: большинству нужен стандартный (features 4.2).</summary>
    public bool IsBaseUrlVisible
    {
        get => _isBaseUrlVisible;
        private set => Set(ref _isBaseUrlVisible, value);
    }

    public string ToggleBaseUrlText => IsBaseUrlVisible ? "стандартный адрес" : "изменить адрес";

    /// <summary>Скрывает поле и сбрасывает адрес на стандартный (пустая строка) — «accounts/update» поймёт как сброс.</summary>
    public RharnessCommand ToggleBaseUrlCommand { get; }

    /// <summary>Свой base URL; пусто — стандартный для провайдера (features 4.2).</summary>
    public string BaseUrl
    {
        get => _baseUrl;
        set => Set(ref _baseUrl, value);
    }
}
