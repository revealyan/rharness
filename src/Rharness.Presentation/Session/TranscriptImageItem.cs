namespace Rharness.Presentation.Session;

/// <summary>
/// Эскиз картинки в транскрипте (features 1.5, R0.4): у реплики человека — из вложений (данные хранит сессия,
/// <see cref="SessionViewModel.AttachmentData"/>), у ответа — когда харнес пришлёт картинку (пока ни один адаптер
/// не делает — коллекция готова). Клик — окно «в полный размер» (Desktop, ImageViewerWindow); без данных — заглушка «файл».
/// </summary>
public sealed class TranscriptImageItem(string name, string mime, byte[]? data) : ViewModelBase
{
    /// <summary>Сторона эскиза в px: больше не рисуем, полный размер — в окне просмотра.</summary>
    public const int ThumbnailMax = 240;

    public string Name { get; } = name;

    public string Mime { get; } = mime;

    /// <summary>Байты картинки; null — данных нет (прошлая сессия, импорт): показываем заглушку.</summary>
    public byte[]? Data { get; } = data;

    public bool HasData => Data is not null;

    public string SizeText => Formatting.Bytes(Data?.LongLength ?? 0);
}
