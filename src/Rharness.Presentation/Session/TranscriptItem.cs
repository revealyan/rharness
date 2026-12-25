using System.Text;

namespace Rharness.Presentation.Session;

/// <summary>
/// Элемент транскрипта сессии; view выбирает шаблон по типу (<c>DataTemplate DataType</c>). Меняет элементы только
/// <see cref="SessionViewModel"/> — в потоке UI (события канала перебрасываются через <see cref="IUiDispatcher"/>).
/// </summary>
public abstract class TranscriptItem : ViewModelBase
{
    protected TranscriptItem(DateTime at) => At = at;

    /// <summary>Момент появления: время события (или отправки — для сообщения человека).</summary>
    public DateTime At { get; }

    /// <summary>Время для строки элемента: «14:05».</summary>
    public string TimeText => Formatting.Time(At);
}

/// <summary>Сообщение человека: текст одного <c>sendMessage</c> (или промпт запуска) — до отправки в канал.</summary>
public sealed class UserMessageItem(string text, DateTime at) : TranscriptItem(at)
{
    public string Text { get; } = text;
}

/// <summary>
/// Ответ агента: склейка <c>textDelta</c> подряд (между другими элементами). <see cref="IsStreaming"/>, пока не придёт
/// другой элемент или конец хода; новая дельта после инструмента или размышления начинает новый элемент.
/// </summary>
public sealed class AssistantTextItem : TranscriptItem
{
    private readonly StringBuilder _buffer = new();
    private bool _isStreaming = true;

    public AssistantTextItem(DateTime at) : base(at)
    {
    }

    public string Text => _buffer.ToString();

    /// <summary>Текст ещё растёт — курсор/анимация печатающегося текста.</summary>
    public bool IsStreaming
    {
        get => _isStreaming;
        private set => Set(ref _isStreaming, value);
    }

    public void Append(string delta)
    {
        _buffer.Append(delta);
        OnPropertyChanged(nameof(Text));
    }

    /// <summary>Конец хода: текст больше не растёт.</summary>
    public void Complete() => IsStreaming = false;
}
