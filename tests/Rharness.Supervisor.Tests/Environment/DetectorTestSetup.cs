using Rharness.Supervisor.Env;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Tests.Accounts;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Env;

/// <summary>
/// Детектор окружения на фейках: PATH — словарь, файлы — память, процессы — заглушка, отвечающая выводом версии
/// по имени инструмента. Реальные процессы не запускаются.
/// </summary>
public sealed class DetectorSetup
{
    public FakeEnvironmentProvider Environment { get; } = new();

    public TestFileSystem FileSystem { get; } = new();

    public FakeProcessRunner Runner { get; } = new();

    public EnvironmentDetector Detector { get; }

    private readonly Dictionary<string, (string Output, int ExitCode)> outputs = new(StringComparer.OrdinalIgnoreCase);

    public DetectorSetup(params string[] pathDirectories)
    {
        Environment.Values["PATH"] = string.Join(Path.PathSeparator, pathDirectories);
        Detector = new EnvironmentDetector(Environment, FileSystem, Runner);
        Runner.OnRun = DefaultRun;
    }

    /// <summary>Запрос версии, отправленный инструменту с этим именем.</summary>
    public ProcessRequest RequestFor(string name) =>
        Runner.Requests.Single(request => Path.GetFileNameWithoutExtension(request.FileName).Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Заготовленный ответ: вывод и код выхода, заданные в <see cref="AddTool"/>; ничего не задано — успех без вывода.</summary>
    public Task<ProcessResult> DefaultRun(ProcessRequest request) =>
        outputs.TryGetValue(Path.GetFileNameWithoutExtension(request.FileName), out var output)
            ? Task.FromResult(new ProcessResult(output.ExitCode, output.Output, string.Empty))
            : Task.FromResult(new ProcessResult(0, string.Empty, string.Empty));

    /// <summary>«Исполняемый файл» в каталоге + что печатает его команда версии.</summary>
    public void AddTool(string directory, string fileName, string versionOutput, int exitCode = 0)
    {
        FileSystem.WriteAllText(Path.Combine(directory, fileName), "fake");
        outputs[Path.GetFileNameWithoutExtension(fileName)] = (versionOutput, exitCode);
    }
}
