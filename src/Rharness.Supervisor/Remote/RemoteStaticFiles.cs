using System.Collections.Concurrent;

namespace Rharness.Supervisor.Remote;

/// <summary>
/// Файлы страницы remote (<c>Remote/www</c>) — ресурсы сборки <c>rharness.www.&lt;имя&gt;</c> (csproj), чтобы не зависеть
/// от раскладки каталога программы. Отдаём только по белому списку имён — никаких путей с «..». Читаем один раз, дальше — из памяти.
/// </summary>
public static class RemoteStaticFiles
{
    public static readonly string[] Names = ["index.html", "app.js", "style.css"];

    private const string Prefix = "rharness.www.";

    private static readonly ConcurrentDictionary<string, byte[]> Cache = new(StringComparer.Ordinal);

    /// <summary>Байты файла или null — такого нет.</summary>
    public static byte[]? Get(string name)
    {
        if (!Names.Contains(name, StringComparer.Ordinal))
        {
            return null;
        }

        return Cache.GetOrAdd(name, static n =>
        {
            using var stream = typeof(RemoteStaticFiles).Assembly.GetManifestResourceStream(Prefix + n);
            if (stream is null)
            {
                return [];
            }

            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }) is { Length: > 0 } bytes ? bytes : null;
    }
}
