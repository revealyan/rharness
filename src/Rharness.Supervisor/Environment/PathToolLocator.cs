using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Env;

/// <summary>
/// Ищет исполняемый файл по каталогам PATH, как where.exe: имя с расширениями <c>.exe</c> <c>.cmd</c> <c>.bat</c>
/// (cmd-обёртки npm и Git лежат именно так). Голое имя берём, только если расширение в нём уже есть: Docker Desktop
/// и nvm кладут рядом с docker.exe sh-скрипт <c>docker</c> без расширения — CreateProcess его не запустит.
/// Пустые записи PATH пропускает — для CreateProcess они значат «текущий каталог», нам это не нужно.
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

    private static IEnumerable<string> Candidates(string name) =>
        Extensions.Any(extension => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            ? [name]
            : Extensions.Select(extension => name + extension);
}
