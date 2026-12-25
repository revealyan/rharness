using System.Text;

namespace Rharness.Presentation.Session;

/// <summary>
/// Размышление агента: склейка <c>thinkingDelta</c> до <c>thinkingEnd</c>. Свёрнуто по умолчанию — состояние
/// оболочки, в протоколе его нет. Заголовок «Размышление · 8 с» — длительность из <c>thinkingEnd</c>.
/// </summary>
public sealed class ThinkingItem : TranscriptItem
{
    private readonly StringBuilder _buffer = new();
    private bool _isExpanded;
    private int? _durationMs;
    private bool _isDone;

    public ThinkingItem(DateTime at) : base(at)
    {
    }

    public string Text => _buffer.ToString();

    /// <summary>Длительность из <c>thinkingEnd</c>; null — размышление не закончилось событием (ход оборвался).</summary>
    public int? DurationMs
    {
        get => _durationMs;
        private set
        {
            if (Set(ref _durationMs, value))
            {
                OnPropertyChanged(nameof(Title));
            }
        }
    }

    /// <summary>Закончено (thinkingEnd или конец хода) — текст больше не растёт.</summary>
    public bool IsDone
    {
        get => _isDone;
        private set
        {
            if (Set(ref _isDone, value))
            {
                OnPropertyChanged(nameof(Title));
            }
        }
    }

    /// <summary>Развёрнуто ли человеком; по умолчанию свёрнуто.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    /// <summary>«Размышление · 8 с»; пока идёт — «Размышление…».</summary>
    public string Title => DurationMs is { } duration
        ? "Размышление · " + Formatting.Duration(duration)
        : IsDone ? "Размышление" : "Размышление…";

    public void Append(string delta)
    {
        _buffer.Append(delta);
        OnPropertyChanged(nameof(Text));
    }

    /// <summary>Закрывает размышление: с длительностью из события или без неё (обрыв хода).</summary>
    public void Finish(int? durationMs)
    {
        DurationMs = durationMs;
        IsDone = true;
    }
}
