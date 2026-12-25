namespace Rharness.Protocol;

/// <summary><c>result</c> запроса <c>env/detect</c> — окружение машины.</summary>
public sealed record EnvDetectResult(EnvTool[] Tools);

/// <summary>Инструмент окружения (git · docker · podman · node · npm · python · uv · dotnet · gh · bash · powershell).</summary>
/// <param name="Found">Найден ли в PATH.</param>
/// <param name="Version">Версия, если найден.</param>
/// <param name="Path">Путь, если найден.</param>
/// <param name="Purpose">«Что даёт» — текст на стороне супервизора.</param>
/// <param name="InstallHint">Команда установки, если не найден.</param>
public sealed record EnvTool(
    string Name,
    bool Found,
    string? Version,
    string? Path,
    string Purpose,
    string? InstallHint = null);
