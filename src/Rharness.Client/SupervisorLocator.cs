namespace Rharness.Client;

/// <summary>
/// Поиск <c>rharness-supervisor</c> по умолчанию: сначала путь из настройки (файл или папка — тогда exe внутри неё,
/// переменные окружения раскрываются), затем рядом с оболочкой (<c>AppContext.BaseDirectory</c>). Имя файла — по платформе.
/// Не запускает ничего — только ищет; без состояния, дёшево создавать.
/// </summary>
public sealed class SupervisorLocator(string? configuredPath = null, string? baseDirectory = null) : ISupervisorLocator
{
    /// <summary>Имя исполнимого файла без расширения (AssemblyName проекта Supervisor).</summary>
    public const string ExeName = "rharness-supervisor";

    private readonly string? _configuredPath = string.IsNullOrWhiteSpace(configuredPath) ? null : configuredPath;
    private readonly string _baseDirectory = baseDirectory ?? AppContext.BaseDirectory;

    /// <summary><c>rharness-supervisor.exe</c> на Windows, без расширения — на других платформах.</summary>
    public static string FileName => OperatingSystem.IsWindows() ? ExeName + ".exe" : ExeName;

    /// <inheritdoc />
    public string? Locate() => Candidates().FirstOrDefault(File.Exists);

    /// <inheritdoc />
    public IReadOnlyList<string> Candidates()
    {
        var list = new List<string>(3);
        if (_configuredPath is { } configured)
        {
            var expanded = Environment.ExpandEnvironmentVariables(configured);
            list.Add(expanded);
            if (Directory.Exists(expanded))
            {
                list.Add(Path.Combine(expanded, FileName));
            }
        }

        list.Add(Path.Combine(_baseDirectory, FileName));
        return list;
    }
}
