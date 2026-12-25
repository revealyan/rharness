using System.ComponentModel;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Env;

/// <summary>
/// Обнаружение окружения (features 3.1–3.3): для каждого инструмента из <see cref="ToolCatalog"/> — путь в PATH,
/// затем команда версии с таймаутом. По одному подряд: 14 процессов без всплеска CPU; зависший не вешает опрос —
/// убивается таймаутом и остаётся «найден, версия неизвестна». Прокси и прочее окружение наследуются.
/// </summary>
public sealed class EnvironmentDetector(IEnvironmentProvider environment, IFileSystem fileSystem, IProcessRunner runner)
{
    public static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(3);

    /// <summary>Ничего не накладываем — только наследованное окружение.</summary>
    public static readonly IReadOnlyDictionary<string, string?> InheritedEnvironment = new Dictionary<string, string?>();

    private readonly PathToolLocator locator = new(environment, fileSystem);

    /// <summary>Все инструменты каталога по порядку.</summary>
    public async Task<IReadOnlyList<ToolInfo>> DetectAsync(CancellationToken cancellationToken = default)
    {
        var results = new List<ToolInfo>(ToolCatalog.All.Count);
        foreach (var tool in ToolCatalog.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await DetectAsync(tool, cancellationToken));
        }

        return results;
    }

    /// <summary>Один инструмент: нет в PATH — «не найден»; есть — спрашиваем версию (cwd — его каталог, .cmd-обёрткам нужен существующий).</summary>
    public async Task<ToolInfo> DetectAsync(ToolDefinition tool, CancellationToken cancellationToken = default)
    {
        var path = locator.Find(tool.Name);
        if (path is null)
        {
            return new ToolInfo(tool.Name, Found: false, Version: null, Path: null, tool.Purpose, tool.InstallHint);
        }

        var request = new ProcessRequest(path, tool.VersionArguments, Path.GetDirectoryName(path)!, InheritedEnvironment, VersionTimeout);
        string? version;
        try
        {
            var result = await runner.RunAsync(request, cancellationToken);
            version = result.Success ? VersionParser.Parse(result.StdOut) : null;
        }
        catch (Win32Exception)
        {
            // Файл в PATH есть, но не запускается (битый exe, доступ) — один инструмент не должен ронять вкладку.
            version = null;
        }

        return new ToolInfo(tool.Name, Found: true, version, path, tool.Purpose, tool.InstallHint);
    }
}
