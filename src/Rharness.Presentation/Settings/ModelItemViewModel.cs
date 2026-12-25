using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>Модель провайдера в списке аккаунта (features 4.3, 4.4): id уходит в <c>session/start.model</c>; имя — если дал провайдер.</summary>
public sealed class ModelItemViewModel(string id, string? displayName, bool isKnown) : ViewModelBase
{
    private bool _isSelected;

    public string Id { get; } = id;

    public string? DisplayName { get; } = displayName;

    /// <summary>Известная модель провайдера (claude-* у Anthropic, glm-* у Z.ai…) — показывается без «показать все».</summary>
    public bool IsKnown { get; } = isKnown;

    public string Title => DisplayName is { Length: > 0 } name ? name : Id;

    /// <summary>Выбрана как база харнеса.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => Set(ref _isSelected, value);
    }
}

/// <summary>
/// Какие модели провайдера считаем «известными» (features 4.4 «другие модели»): по умолчанию список показывает их,
/// «показать все» открывает остальные ниже. ? решение дочки: префиксы — по провайдеру, у Anthropic — claude-*;
/// native-аккаунту харнеса Claude оставляем claude-*. Поиск идёт по всему списку.
/// </summary>
public static class KnownModels
{
    public static IReadOnlyList<string> For(AccountProvider? provider) => provider switch
    {
        AccountProvider.Zai => ["glm-"],
        AccountProvider.Openai => ["gpt-", "o1", "o3", "o4", "chatgpt-"],
        _ => ["claude-"],
    };

    public static bool IsKnown(string id, IReadOnlyList<string> prefixes) =>
        prefixes.Any(prefix => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}
