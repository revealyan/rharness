namespace Rharness.Supervisor.Files;

/// <summary>
/// Расширение → язык (для подсветки в оболочке, идентификаторы как у TextMate/VS Code) и MIME (бинарные файлы, картинки).
/// Таблицы в коде, без новых пакетов. Неизвестное расширение — язык null, MIME <c>application/octet-stream</c>.
/// </summary>
public static class FileTypes
{
    private static readonly Dictionary<string, string> Languages = new(StringComparer.OrdinalIgnoreCase)
    {
        [".cs"] = "csharp", [".csx"] = "csharp", [".fs"] = "fsharp", [".vb"] = "vb",
        [".js"] = "javascript", [".mjs"] = "javascript", [".cjs"] = "javascript", [".jsx"] = "javascriptreact",
        [".ts"] = "typescript", [".tsx"] = "typescriptreact", [".vue"] = "vue",
        [".json"] = "json", [".jsonc"] = "json", [".json5"] = "json", [".ndjson"] = "json",
        [".md"] = "markdown", [".mdx"] = "markdown", [".markdown"] = "markdown",
        [".xml"] = "xml", [".xaml"] = "xml", [".axaml"] = "xml", [".csproj"] = "xml", [".props"] = "xml", [".targets"] = "xml", [".resx"] = "xml", [".slnx"] = "xml", [".svg"] = "xml",
        [".py"] = "python", [".pyi"] = "python", [".go"] = "go", [".rs"] = "rust", [".java"] = "java", [".kt"] = "kotlin", [".kts"] = "kotlin", [".swift"] = "swift",
        [".c"] = "c", [".h"] = "c", [".cpp"] = "cpp", [".cc"] = "cpp", [".cxx"] = "cpp", [".hpp"] = "cpp", [".hh"] = "cpp",
        [".cshtml"] = "razor", [".razor"] = "razor", [".css"] = "css", [".scss"] = "scss", [".sass"] = "sass", [".less"] = "less",
        [".html"] = "html", [".htm"] = "html", [".sql"] = "sql",
        [".sh"] = "shell", [".bash"] = "shell", [".zsh"] = "shell", [".ps1"] = "powershell", [".psm1"] = "powershell", [".bat"] = "bat", [".cmd"] = "bat",
        [".yml"] = "yaml", [".yaml"] = "yaml", [".toml"] = "toml", [".ini"] = "ini", [".cfg"] = "ini", [".conf"] = "ini", [".editorconfig"] = "ini",
        [".txt"] = "plaintext", [".log"] = "plaintext", [".csv"] = "plaintext", [".diff"] = "diff", [".patch"] = "diff",
        [".lua"] = "lua", [".php"] = "php", [".rb"] = "ruby", [".pl"] = "perl", [".r"] = "r", [".dockerfile"] = "dockerfile",
    };

    private static readonly Dictionary<string, string> SpecialNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["dockerfile"] = "dockerfile", ["makefile"] = "makefile", ["cmakelists.txt"] = "cmake", [".gitignore"] = "ignore", [".gitattributes"] = "ignore", [".env"] = "properties",
    };

    private static readonly Dictionary<string, string> Mimes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".gif"] = "image/gif", [".webp"] = "image/webp",
        [".bmp"] = "image/bmp", [".ico"] = "image/x-icon", [".svg"] = "image/svg+xml", [".avif"] = "image/avif",
        [".pdf"] = "application/pdf", [".zip"] = "application/zip", [".7z"] = "application/x-7z-compressed", [".gz"] = "application/gzip",
        [".exe"] = "application/vnd.microsoft.portable-executable", [".dll"] = "application/octet-stream", [".so"] = "application/octet-stream", [".dylib"] = "application/octet-stream",
        [".mp4"] = "video/mp4", [".webm"] = "video/webm", [".mp3"] = "audio/mpeg", [".wav"] = "audio/wav", [".ogg"] = "audio/ogg", [".woff"] = "font/woff", [".woff2"] = "font/woff2", [".ttf"] = "font/ttf",
        [".sqlite"] = "application/vnd.sqlite3", [".db"] = "application/octet-stream", [".class"] = "application/java-vm", [".wasm"] = "application/wasm",
    };

    public const string DefaultMime = "application/octet-stream";

    public static string? LanguageOf(string fileName)
    {
        var name = Path.GetFileName(fileName);
        if (SpecialNames.TryGetValue(name, out var special))
        {
            return special;
        }

        return Languages.TryGetValue(Path.GetExtension(name), out var language) ? language : null;
    }

    public static string MimeOf(string fileName) =>
        Mimes.TryGetValue(Path.GetExtension(fileName), out var mime) ? mime : DefaultMime;

    /// <summary>Форматы, которые <c>files/image</c> отдаёт как картинку (плюс любые другие — файл уходит с MIME по расширению).</summary>
    public static bool IsImage(string fileName) =>
        Path.GetExtension(fileName).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp" or ".ico" or ".svg" or ".avif";
}
