namespace Rharness.Presentation.Session;

/// <summary>
/// Чем показывать файл (панель «Файлы», features 3.5): вид просмотра по расширению — картинка, PDF, видео/аудио,
/// Markdown, иначе текст (бинарность супервизор определит при чтении). Минимум «как в VS Code»: форматы image preview
/// и встроенного media preview — `references-2/vscode.md`, A.3 и A.5.
/// </summary>
public static class FileKinds
{
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".jpe", ".gif", ".bmp", ".webp", ".avif", ".ico", ".svg",
    };

    private static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".webm", ".mov", ".mkv", ".avi",
    };

    private static readonly HashSet<string> Audios = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".ogg", ".oga", ".flac", ".m4a",
    };

    private static readonly HashSet<string> Markdown = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".markdown", ".mdx",
    };

    public static FilePreviewKind KindOf(string path)
    {
        var extension = ExtensionOf(path);
        if (extension.Length == 0)
        {
            return FilePreviewKind.Text;
        }

        if (Images.Contains(extension))
        {
            return FilePreviewKind.Image;
        }

        if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return FilePreviewKind.Pdf;
        }

        return Videos.Contains(extension) || Audios.Contains(extension) ? FilePreviewKind.Media : Markdown.Contains(extension) ? FilePreviewKind.Markdown : FilePreviewKind.Text;
    }

    /// <summary>Расширение с точкой, нижним регистром; нет — пусто (файл <c>Makefile</c>, <c>.gitignore</c> — без расширения).</summary>
    public static string ExtensionOf(string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        var dot = name.LastIndexOf('.');
        return dot <= 0 ? string.Empty : name[dot..].ToLowerInvariant();
    }
}
