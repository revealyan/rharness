namespace Rharness.Presentation.Session;

/// <summary>Режим транскрипта (feature 10.3, «Normal ▾» в шапке чата): Normal прячет размышления, Thinking и Verbose — показывают.</summary>
public enum TranscriptMode
{
    Normal,
    Thinking,
    Verbose,
}

/// <summary>Режим транскрипта — чип в шапке чата; влияет только на видимость <see cref="ThinkingItem"/> в транскрипте.</summary>
public sealed partial class SessionViewModel
{
    /// <summary>Варианты чипа «Normal ▾».</summary>
    public static IReadOnlyList<ChipOption<TranscriptMode>> ModeOptions { get; } =
    [
        new(TranscriptMode.Normal, "Normal"),
        new(TranscriptMode.Thinking, "Thinking"),
        new(TranscriptMode.Verbose, "Verbose"),
    ];

    /// <summary>Режим, который выбрал человек; по умолчанию Normal.</summary>
    public ChoiceChipViewModel<TranscriptMode> Mode { get; } = new("Режим", hint: "Normal — без размышлений; Thinking и Verbose — с размышлениями");

    /// <summary>Показывать ли элементы «Размышление» в транскрипте (view биндит видимость шаблона).</summary>
    public bool ShowsThinking => Mode.Selected?.Value != TranscriptMode.Normal;

    private void InitMode()
    {
        Mode.SetOptions(ModeOptions, TranscriptMode.Normal);
        Mode.SelectionChanged += _ => OnPropertyChanged(nameof(ShowsThinking));
    }
}
