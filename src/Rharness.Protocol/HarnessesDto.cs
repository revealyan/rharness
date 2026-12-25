namespace Rharness.Protocol;

/// <summary>Состояние установки харнеса.</summary>
public enum HarnessState { NotInstalled, Installed, InstalledOutdated }

/// <summary>Фаза установки в уведомлении <c>harnesses/installProgress</c>.</summary>
public enum InstallPhase { Download, Verify, Unpack, Runtime }

/// <summary><c>result</c> запроса <c>harnesses/catalog</c> — статичный каталог с закреплённой версией.</summary>
public sealed record HarnessesCatalogResult(CatalogEntry[] Harnesses);

/// <summary>Строка каталога.</summary>
/// <param name="SizeBytes">Размер загрузки, если известен.</param>
public sealed record CatalogEntry(string Name, string Title, string Version, long? SizeBytes = null);

/// <summary><c>params</c> запроса <c>harnesses/install</c> — долгий запрос; прогресс — уведомлениями.</summary>
public sealed record HarnessesInstallParams(string Harness);

/// <summary><c>result</c> запроса <c>harnesses/install</c> — по окончании установки.</summary>
public sealed record HarnessesInstallResult(HarnessStatus Harness);

/// <summary><c>result</c> запроса <c>harnesses/status</c>.</summary>
public sealed record HarnessesStatusResult(HarnessStatus[] Harnesses);

/// <summary>Состояние харнеса: возможности (<c>capabilities</c>) харнеса живут здесь и в результате <c>session/start</c>.</summary>
/// <param name="State"><see cref="HarnessState"/>.</param>
/// <param name="InstalledVersion">Версия установленного.</param>
/// <param name="Path">Путь к исполнимому файлу.</param>
/// <param name="Capabilities">Возможности харнеса, например <c>thinking</c>, <c>usage</c>, <c>fileEdit</c>, <c>command</c>, <c>approval</c>, <c>interrupt</c>.</param>
public sealed record HarnessStatus(
    string Name,
    HarnessState State,
    string? InstalledVersion,
    string? Path,
    string[] Capabilities);

/// <summary>Уведомление <c>harnesses/installProgress</c>; <c>message</c> — сырым текстом (сеть, зеркало, checksum).</summary>
public sealed record InstallProgressNotification(
    string Harness,
    InstallPhase Phase,
    long? ReceivedBytes = null,
    long? TotalBytes = null,
    string? Message = null);
