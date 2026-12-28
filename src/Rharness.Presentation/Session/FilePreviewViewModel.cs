using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>Чем показать файл в панели «Файлы»: выбирает view-model по расширению, до запроса содержимого.</summary>
public enum FilePreviewKind
{
    /// <summary>Текст/код: моно, без подсветки (подсветка — позже).</summary>
    Text,

    /// <summary>Markdown: рендер (Markdown.Avalonia, CommonMark; KaTeX/Mermaid — позже).</summary>
    Markdown,

    /// <summary>Картинка (png, jpg, gif, webp, svg…): <c>files/image</c> → Bitmap.</summary>
    Image,

    /// <summary>PDF: без пакета рендерить нечем — «открыть внешним».</summary>
    Pdf,

    /// <summary>Видео/аудио: Avalonia на Windows без MediaPlayer — «открыть внешним».</summary>
    Media,

    /// <summary>Бинарник (NUL в первых 8 КБ): только размер и mime.</summary>
    Binary,
}

/// <summary>
/// Просмотр файла в панели «Файлы» (features 3.5): путь, вид (<see cref="FilePreviewKind"/> по расширению), текст
/// (<c>files/read</c>) или картинка base64 (<c>files/image</c>), флаги «обрезан» и «внешним». Не знает, как рисовать —
/// вид в Desktop выбирает шаблон по <see cref="Kind"/>.
/// </summary>
public sealed class FilePreviewViewModel : ViewModelBase
{
    private string? _text;
    private string? _imageBase64;
    private string? _error;
    private bool _isLoading;

    public FilePreviewViewModel(string path, FilePreviewKind kind, string? language = null)
    {
        Path = path;
        Kind = kind;
        Language = language;
    }

    /// <summary>Путь с <c>/</c> относительно корня проекта.</summary>
    public string Path { get; }

    public FilePreviewKind Kind { get; }

    /// <summary>Язык по расширению, как его понял супервизор (<c>csharp</c>, <c>markdown</c>…); null — неизвестно.</summary>
    public string? Language { get; private set; }

    /// <summary>Имя файла без каталога.</summary>
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];

    /// <summary>Полный размер файла в байтах (даже если содержимое обрезано).</summary>
    public long Size { get; internal set; }

    /// <summary>Текст (UTF-8) для текста/Markdown; null — ещё не прочитан или не текст.</summary>
    public string? Text
    {
        get => _text;
        private set => Set(ref _text, value);
    }

    /// <summary>Картинка base64 (<c>files/image</c>); null — ещё не прочитана или не картинка.</summary>
    public string? ImageBase64
    {
        get => _imageBase64;
        private set => Set(ref _imageBase64, value);
    }

    /// <summary>Содержимое обрезано по maxBytes (1 МБ) или файл бинарный — показываем заметку.</summary>
    public bool Truncated { get; private set; }

    /// <summary>Прочитали, показать нечем (NUL в первых 8 КБ) — только mime и размер.</summary>
    public bool Binary { get; private set; }

    public string? Mime { get; private set; }

    /// <summary>Читаем содержимое (для «…» в шапке просмотренной области).</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set => Set(ref _isLoading, value);
    }

    /// <summary>Ошибка чтения по-русски (файл ушёл, больше лимита, нет прав); null — всё хорошо.</summary>
    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    /// <summary>Вид требует внешнего приложения (PDF, видео) — кнопка «Открыть внешним».</summary>
    public bool OpensExternally => Kind is FilePreviewKind.Pdf or FilePreviewKind.Media;

    /// <summary>Показывать текст (текст или Markdown).</summary>
    public bool HasText => Text is not null;

    /// <summary>Нужно ли читать содержимое через канал (внешние и бинарные не читаем).</summary>
    public bool NeedsContent => Kind is FilePreviewKind.Text or FilePreviewKind.Markdown or FilePreviewKind.Image;

    /// <summary>«Открыто внешним»: View вызывает, когда кнопка нажата — запоминаем, чтобы не читать.</summary>
    public void MarkOpenedExternally() => Error = null;

    public void ApplyText(FilesReadResult result)
    {
        Size = result.Size;
        Truncated = result.Truncated;
        Binary = result.Binary;
        Mime = result.Mime;
        Language = result.Language ?? Language;
        Text = result.Content;
        Error = null;
        IsLoading = false;
    }

    public void ApplyImage(string base64, string? mime)
    {
        ImageBase64 = base64;
        Mime = mime;
        Error = null;
        IsLoading = false;
    }

    public void Fail(string message)
    {
        Error = message;
        IsLoading = false;
    }

    public void BeginLoad()
    {
        IsLoading = true;
        Error = null;
    }
}
