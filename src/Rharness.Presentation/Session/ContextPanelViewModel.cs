using System.Collections.Specialized;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Разделитель в транскрипте «Контекст сжат: 25k → 2k» — по <c>compactBoundary</c> (features 3.2/3.10, R0.6b): раньше
/// история до этой точки заменена саммари; ставится по <c>/compact</c> из меню команд и при автокомпакте харнеса.
/// </summary>
public sealed class CompactBoundaryItem(CompactTrigger trigger, int? preTokens, int? postTokens, int? durationMs, DateTime at) : TranscriptItem(at)
{
    public CompactTrigger Trigger { get; } = trigger;

    public int? PreTokens { get; } = preTokens;

    public int? PostTokens { get; } = postTokens;

    public int? DurationMs { get; } = durationMs;

    public bool IsManual => Trigger == CompactTrigger.Manual;

    /// <summary>«Контекст сжат: 25k → 2k · 33 с»; вручную — «Контекст сжат (/compact): …».</summary>
    public string Summary
    {
        get
        {
            var text = "Контекст сжат" + (IsManual ? " (/compact)" : string.Empty) + ": "
                + (PreTokens is { } pre ? Formatting.TokensShort(pre) : "—") + " → " + (PostTokens is { } post ? Formatting.TokensShort(post) : "—");
            return DurationMs is { } duration ? text + " · " + Formatting.Duration(duration) : text;
        }
    }
}

/// <summary>
/// Панель «Контекст» (features 3.2/3.3, минимум R0.6b): сколько из скольки (кольцо и полоса), вход/выход, кэш, до автокомпакта
/// («сожмётся на 80 %») и кнопка «Сжать» — slash-команда <c>/compact</c> из <see cref="AgentCommandsViewModel"/>, если харнес её даёт.
/// </summary>
public sealed class ContextPanelViewModel : ViewModelBase
{
    private readonly AgentCommandsViewModel _commands;

    public ContextPanelViewModel(UsageViewModel usage, AgentCommandsViewModel commands)
    {
        Usage = usage;
        _commands = commands;
        commands.Menu.CollectionChanged += OnMenuChanged;
    }

    public UsageViewModel Usage { get; }

    /// <summary>«Сжать» — <c>/compact</c> харнесу; null — харнес без slashCommands (кнопка не рисуется).</summary>
    public RharnessCommand? CompactCommand => _commands.SlashCommand("compact");

    /// <summary>«Сожмётся на 80 %» — порог автокомпакта харнеса (Claude Code); для простоты — константа.</summary>
    public const int AutoCompactPercent = 80;

    public string AutoCompactText => $"Сожмётся на {AutoCompactPercent} % — тогда харнес начнёт забывать начало разговора; сжать вручную — /compact.";

    private void OnMenuChanged(object? sender, NotifyCollectionChangedEventArgs e) => OnPropertyChanged(nameof(CompactCommand));
}
