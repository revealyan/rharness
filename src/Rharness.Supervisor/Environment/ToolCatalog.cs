namespace Rharness.Supervisor.Env;

/// <summary>
/// Какие инструменты ищем (features 3.1) и что каждый даёт (3.2). Версию спрашиваем у <c>--version</c>; исключения —
/// PowerShell (версию выдаёт $PSVersionTable) и WSL (список дистрибутивов). Подсказки — для winget.
/// </summary>
public sealed class ToolCatalog
{
    public static IReadOnlyList<ToolDefinition> All { get; } =
    [
        new("git", ["--version"], "для диффов и worktree", "winget install Git.Git"),
        new("docker", ["--version"], "изоляция сессий", "winget install Docker.DockerDesktop"),
        new("podman", ["--version"], "изоляция сессий без Docker Desktop", "winget install RedHat.Podman"),
        new("node", ["--version"], "запуск npm-харнесов и их инструментов; установкам rharness хватает приватного Node", "winget install OpenJS.NodeJS.LTS"),
        new("npm", ["--version"], "ставит харнесы и плагины; установкам rharness не нужен", "winget install OpenJS.NodeJS.LTS"),
        new("python", ["--version"], "скрипты инструментов и MCP-серверов", "winget install Python.Python.3.12"),
        new("uv", ["--version"], "быстрые Python-окружения и пакеты", "winget install astral-sh.uv"),
        new("dotnet", ["--version"], "сборка .NET-проектов; самой оболочке rharness не нужен", "winget install Microsoft.DotNet.SDK.10"),
        new("gh", ["--version"], "GitHub из харнеса: PR, issue, релизы", "winget install GitHub.cli"),
        new("rg", ["--version"], "ripgrep — быстрый поиск по коду, им пользуется харнес", "winget install BurntSushi.ripgrep.MSVC"),
        new("bash", ["--version"], "харнес запускает команды через него (Git Bash)", "winget install Git.Git"),
        new("pwsh", ["-NoProfile", "-Command", "$PSVersionTable.PSVersion.ToString()"], "PowerShell 7 — скрипты и команды харнеса", "winget install Microsoft.PowerShell"),
        new("powershell", ["-NoProfile", "-Command", "$PSVersionTable.PSVersion.ToString()"], "Windows PowerShell 5.1 — встроен"),
        new("wsl", ["--list", "--quiet"], "запускать харнесы в Linux", "wsl --install"),
    ];

    private ToolCatalog()
    {
    }
}
