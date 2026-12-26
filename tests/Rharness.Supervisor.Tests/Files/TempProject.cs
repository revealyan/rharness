using System.Diagnostics;
using System.Text;

namespace Rharness.Supervisor.Tests.Files;

/// <summary>
/// Временный проект в %TEMP%\rharness-files\&lt;guid&gt;: настоящие файлы и каталоги (блоки Files и Git работают с диском
/// напрямую), файлы — UTF-8 без BOM, джанкшн через <c>mklink /J</c> (прав не нужно, в отличие от симлинка). Dispose удаляет всё.
/// </summary>
internal class TempProject : IDisposable
{
    public TempProject(string prefix = "rharness-files")
    {
        Root = Path.Combine(Path.GetTempPath(), prefix, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    /// <summary>Каталог (с родителями) по относительному пути; «/» понимается.</summary>
    public string Dir(string relative)
    {
        var path = Full(relative);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Текстовый файл UTF-8 без BOM.</summary>
    public string File(string relative, string content) => Bytes(relative, Encoding.UTF8.GetBytes(content));

    /// <summary>Файл с заданными байтами.</summary>
    public string Bytes(string relative, byte[] bytes)
    {
        var path = Full(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllBytes(path, bytes);
        return path;
    }

    public string Full(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Джанкшн <paramref name="linkRelative"/> → <paramref name="target"/>; null — если mklink не удался (тесты пропускают проверку).</summary>
    public string? Junction(string linkRelative, string target)
    {
        var link = Full(linkRelative);
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{link}\" \"{target}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.WaitForExit();
        return process.ExitCode == 0 && Directory.Exists(link) ? link : null;
    }

    public void Dispose()
    {
        try
        {
            // объекты git лежат с атрибутом «только чтение» — без его снятия удаление падает
            foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
            {
                System.IO.File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(Root, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // занят чем-то ещё — останется во %TEMP%, не мешает
        }
    }
}
