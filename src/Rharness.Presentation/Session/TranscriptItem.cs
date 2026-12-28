using System.Text;
using Rharness.Protocol;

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

/// <summary>
/// Сообщение человека: текст одного <c>sendMessage</c> (или промпт запуска) — ставится в транскрипт в момент отправки.
/// R0.4: вложения — только сведения (<see cref="AttachmentInfo"/>), картинки — эскизами (<see cref="Images"/>, данные
/// резолвит <paramref name="resolve"/> по имени); <see cref="IsQueued"/> — реплика отправлена во время хода и ждёт
/// его конца в очереди супервизора (features 1.19): Esc вернёт её в композер.
/// </summary>
public sealed class UserMessageItem(string text, DateTime at, IReadOnlyList<AttachmentInfo>? attachments = null, Func<string, byte[]?>? resolve = null)
    : TranscriptItem(at)
{
    private bool _isQueued;

    public string Text { get; } = text;

    /// <summary>Все вложения реплики (имя, mime, размер); пусто — без вложений.</summary>
    public IReadOnlyList<AttachmentInfo> Attachments { get; } = attachments ?? [];

    public bool HasAttachments => Attachments.Count > 0;

    /// <summary>Картинки реплики — эскизы ≤ 240 px; клик — в полный размер.</summary>
    public IReadOnlyList<TranscriptImageItem> Images { get; } = attachments?
        .Where(info => AttachmentFiles.IsImage(info.Mime))
        .Select(info => new TranscriptImageItem(info.Name, info.Mime, resolve?.Invoke(info.Name)))
        .ToArray() ?? [];

    public bool HasImages => Images.Count > 0;

    /// <summary>Файлы (не картинки) — чипами под текстом.</summary>
    public IReadOnlyList<AttachmentInfo> Files { get; } = attachments?
        .Where(info => !AttachmentFiles.IsImage(info.Mime))
        .ToArray() ?? [];

    public bool HasFiles => Files.Count > 0;

    /// <summary>Отправлено, пока шёл ход — стоит в очереди супервизора, харнес ещё не получил («в очереди»).</summary>
    public bool IsQueued
    {
        get => _isQueued;
        set => Set(ref _isQueued, value);
    }

    /// <summary>Эхо <c>userMessage</c> пришло — реплика ушла харнесу, пометка «в очереди» снимается.</summary>
    public void MarkSent() => IsQueued = false;
}

/// <summary>
/// Ответ агента: склейка <c>textDelta</c> подряд (между другими элементами). <see cref="IsStreaming"/>, пока не придёт
/// другой элемент или конец хода; новая дельта после инструмента или размышления начинает новый элемент.
/// <see cref="Images"/> — картинки ответа (features 1.5): пока ни один адаптер их не присылает, коллекция готова.
/// </summary>
public sealed class AssistantTextItem : TranscriptItem
{
    private readonly StringBuilder _buffer = new();
    private bool _isStreaming = true;

    public AssistantTextItem(DateTime at) : base(at)
    {
    }

    public string Text => _buffer.ToString();

    /// <summary>Картинки в ответе — эскизами; пусто, пока харнес не присылает image-блоки.</summary>
    public IReadOnlyList<TranscriptImageItem> Images { get; } = [];

    public bool HasImages => Images.Count > 0;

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
