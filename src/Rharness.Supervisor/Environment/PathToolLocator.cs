using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Env;

/// <summary>
/// Ищет исполняемый файл по каталогам PATH, как where.exe: сначала имя как есть, затем с расширениями
/// <c>.exe</c> <c>.cmd</c> <c>.bat</c> (cmd-обёртки npm и Git лежат именно так). Пустые записи PATH пропускает —
/// для CreateProcess они значат «текущий каталог», нам это не нужно.
/// </summary>
public sealed class PathToolLocator(IEnvironmentProvider environment, IFileSystem fileSystem)
{
    public static readonly string[] Extensions = [".exe", ".cmd", ".bat"];

    public const string PathVariable = "PATH";

    /// <summary>Полный путь к первому найденному или null.</summary>
    public string? Find(string name)
    {
        foreach (var directory in Directories())
        {
            foreach (var candidate in Candidates(name))
            {
                var path = Path.Combine(directory, candidate);
                if (fileSystem.FileExists(path))
                {
                    return path;
                }
            }
        }

        return null;
    }

    private IEnumerable<string> Directories() =>
        (environment.GetEnvironmentVariable(PathVariable) ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static IEnumerable<string> Candidates(string name)
    {
        yield return name;
        foreach (var extension in Extensions)
        {
            yield return name + extension;
        }
    }
}
