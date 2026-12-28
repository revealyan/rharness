using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Токены и контекст сессии — из последнего <c>usage</c> (cap <c>usage</c>; харнес без него — числа пустые, UI не рисует).
/// ctx% = <c>contextUsedTokens / contextWindowTokens</c> (раздел 4 протокола).
/// </summary>
public sealed class UsageViewModel : ViewModelBase
{
    private int? _inputTokens;
    private int? _outputTokens;
    private int? _cacheReadTokens;
    private int? _cacheWriteTokens;
    private int? _contextUsedTokens;
    private int? _contextWindowTokens;

    public int? InputTokens
    {
        get => _inputTokens;
        private set => Set(ref _inputTokens, value);
    }

    public int? OutputTokens
    {
        get => _outputTokens;
        private set => Set(ref _outputTokens, value);
    }

    public int? CacheReadTokens
    {
        get => _cacheReadTokens;
        private set => Set(ref _cacheReadTokens, value);
    }

    public int? CacheWriteTokens
    {
        get => _cacheWriteTokens;
        private set => Set(ref _cacheWriteTokens, value);
    }

    public int? ContextUsedTokens
    {
        get => _contextUsedTokens;
        private set => Set(ref _contextUsedTokens, value);
    }

    public int? ContextWindowTokens
    {
        get => _contextWindowTokens;
        private set => Set(ref _contextWindowTokens, value);
    }

    /// <summary>Доля окна контекста, 0..1; null — харнес не прислал окно.</summary>
    public double? ContextFraction => ContextUsedTokens is { } used && ContextWindowTokens is { } window && window > 0 ? (double)used / window : null;

    /// <summary>«62%» — для контекст-метра в композере.</summary>
    public string ContextText => Formatting.Percent(ContextFraction);

    /// <summary>Поповер контекста (кадр H): «82 400 / 200 000 токенов»; нет окна или расхода — «—».</summary>
    public string ContextTokensText => ContextUsedTokens is { } used && ContextWindowTokens is { } window
        ? $"{Formatting.Tokens(used)} / {Formatting.Tokens(window)} токенов"
        : "—";

    public string InputText => InputTokens is { } input ? Formatting.Tokens(input) : "—";

    public string OutputText => OutputTokens is { } output ? Formatting.Tokens(output) : "—";

    /// <summary>Кэш панели «Контекст» (R0.6b): «чтение 12 000 · запись 3 400»; харнес не прислал — «—».</summary>
    public string CacheText => CacheReadTokens is { } read || CacheWriteTokens is { } write
        ? "чтение " + (CacheReadTokens is { } r ? Formatting.Tokens(r) : "—") + " · запись " + (CacheWriteTokens is { } w ? Formatting.Tokens(w) : "—")
        : "—";

    /// <summary>Харнес прислал usage — можно показывать токены.</summary>
    public bool HasUsage => InputTokens is not null || OutputTokens is not null;

    public void Apply(UsageEvent usage)
    {
        InputTokens = usage.InputTokens;
        OutputTokens = usage.OutputTokens;
        CacheReadTokens = usage.CacheReadTokens;
        CacheWriteTokens = usage.CacheWriteTokens;

        // прерванный ход присылает usage с нулями (находка живой проверки R0.4b: после Esc метр контекста падал на 0 %) —
        // расход хода записываем как есть, а контекст оставляем последний известный
        var keepContext = usage.ContextUsedTokens is null or 0 && ContextUsedTokens is > 0;
        if (!keepContext)
        {
            ContextUsedTokens = usage.ContextUsedTokens;
            ContextWindowTokens = usage.ContextWindowTokens;
        }

        RaiseChanged(nameof(ContextFraction), nameof(ContextText), nameof(ContextTokensText), nameof(InputText), nameof(OutputText), nameof(CacheText), nameof(HasUsage));
    }

    public void Reset()
    {
        InputTokens = OutputTokens = CacheReadTokens = CacheWriteTokens = ContextUsedTokens = ContextWindowTokens = null;
        RaiseChanged(nameof(ContextFraction), nameof(ContextText), nameof(ContextTokensText), nameof(InputText), nameof(OutputText), nameof(CacheText), nameof(HasUsage));
    }
}
