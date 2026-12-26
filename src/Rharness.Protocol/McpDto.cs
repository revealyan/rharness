namespace Rharness.Protocol;

/// <summary>Транспорт MCP-сервера: локальный процесс (stdio) или удалённый (http — streamable-http, sse).</summary>
public enum McpTransport { Stdio, Http, Sse }

/// <summary>Откуда сервер в нашем реестре: установлен из публичного реестра MCP или добавлен вручную.</summary>
public enum McpSource { Registry, Manual }

/// <summary>Реестр пакетов в записи публичного реестра (server.json: <c>registryType</c>).</summary>
public enum McpPackageRegistry { Npm, Pypi, Oci }

/// <summary>Репозиторий сервера: адрес и хостинг (<c>github</c>, <c>gitlab</c>).</summary>
public sealed record McpRepositoryInfo(string Url, string? Source = null);

/// <summary>
/// Заголовок удалённого сервера в реестре: имя обязательно; <see cref="Value"/> — шаблон с подстановкой
/// (<c>Bearer {token}</c>), <see cref="IsRequired"/>/<see cref="IsSecret"/> — подсказки оболочке, о чём спросить.
/// </summary>
public sealed record McpRegistryHeader(string Name, string? Description = null, string? Value = null, bool? IsSecret = null, bool? IsRequired = null);

/// <summary>Удалённый сервер в реестре: <c>type</c> — <c>streamable-http</c> или <c>sse</c>.</summary>
public sealed record McpRegistryRemote(string Type, string Url, IReadOnlyList<McpRegistryHeader>? Headers = null);

/// <summary>Переменная окружения, которую ждёт пакет: имя, формат, секрет ли (об этом спрашиваем пользователя).</summary>
public sealed record McpRegistryVariable(string Name, string? Description = null, string? Format = null, bool? IsSecret = null);

/// <summary>Аргумент запуска пакета: <c>named</c> (<see cref="Name"/>, <see cref="Value"/>) или <c>positional</c> (только значение).</summary>
public sealed record McpRegistryArgument(string Type, string? Name, string? Value, IReadOnlyDictionary<string, McpRegistryVariable>? Variables = null);

/// <summary>Пакет сервера в реестре: <c>npx -y name@version</c> (npm), <c>uvx</c> (pypi), <c>docker run</c> (oci).</summary>
public sealed record McpRegistryPackage(
    McpPackageRegistry Registry,
    string Name,
    string? Version = null,
    string? RuntimeHint = null,
    IReadOnlyList<McpRegistryArgument>? RuntimeArguments = null,
    IReadOnlyList<McpRegistryArgument>? PackageArguments = null,
    IReadOnlyList<McpRegistryVariable>? EnvironmentVariables = null);

/// <summary>
/// Запись публичного реестра (registry.modelcontextprotocol.io, формат server.json). <see cref="Id"/> — уникальное имя
/// сервера (<c>io.github.upstash/context7</c>), <see cref="Name"/> — заголовок (<c>title</c>) или имя, если заголовка нет.
/// </summary>
public sealed record McpRegistryEntry(
    string Id,
    string Name,
    string? Description = null,
    McpRepositoryInfo? Repository = null,
    string? Version = null,
    IReadOnlyList<McpRegistryRemote>? Remotes = null,
    IReadOnlyList<McpRegistryPackage>? Packages = null,
    IReadOnlyList<string>? Tags = null);

/// <summary><c>params</c> <c>mcp/registry</c>: поиск по реестру и курсор следующей страницы.</summary>
public sealed record McpRegistryParams(string? Query = null, string? Cursor = null);

/// <summary><c>result</c> <c>mcp/registry</c>: страница записей и курсор (null — страница последняя).</summary>
public sealed record McpRegistryResult(IReadOnlyList<McpRegistryEntry> Entries, string? NextCursor = null);

/// <summary>
/// Спецификация сервера в нашем реестре. Для <see cref="McpTransport.Stdio"/> нужны <see cref="Command"/> и <see cref="Args"/>,
/// для удалённых — <see cref="Url"/> и <see cref="Headers"/>. Значения <see cref="Env"/> и <see cref="Headers"/> — секреты:
/// супервизор хранит их в хранилище секретов (DPAPI), в ответах отдаёт маски.
/// </summary>
public sealed record McpServerSpec(
    McpTransport Transport,
    string? Command = null,
    IReadOnlyList<string>? Args = null,
    Dictionary<string, string>? Env = null,
    string? Url = null,
    Dictionary<string, string>? Headers = null);

/// <summary>
/// <c>params</c> <c>mcp/add</c>: либо готовый <see cref="Spec"/> (source = manual), либо запись реестра —
/// <see cref="RegistryId"/> и <see cref="RegistryVersion"/>; тогда спецификацию собирает супервизор, а <see cref="Env"/>
/// и <see cref="Headers"/> — значения секретов, которые запросил пакет или удалённый сервер.
/// </summary>
public sealed record McpAddParams(
    string Name,
    McpServerSpec? Spec = null,
    string? RegistryId = null,
    string? RegistryVersion = null,
    Dictionary<string, string>? Env = null,
    Dictionary<string, string>? Headers = null);

/// <summary>Сервер в нашем реестре; <see cref="Env"/> и <see cref="Headers"/> — ключи с масками значений.</summary>
public sealed record McpServerInfo(
    string Id,
    string Name,
    McpTransport Transport,
    bool Enabled,
    McpSource Source,
    string? Command = null,
    IReadOnlyList<string>? Args = null,
    Dictionary<string, string>? Env = null,
    string? Url = null,
    Dictionary<string, string>? Headers = null);

/// <summary><c>result</c> <c>mcp/list</c>.</summary>
public sealed record McpListResult(IReadOnlyList<McpServerInfo> Servers);

/// <summary><c>params</c> <c>mcp/update</c>: новое имя и/или спецификация целиком (секреты в spec.env/headers заменяются).</summary>
public sealed record McpUpdateParams(string Id, string? Name = null, McpServerSpec? Spec = null);

/// <summary><c>params</c> <c>mcp/remove</c>.</summary>
public sealed record McpIdParams(string Id);

/// <summary><c>params</c> <c>mcp/toggle</c>: <see cref="Enabled"/> обязателен (null — ошибка, а не «выключить»).</summary>
public sealed record McpToggleParams(string Id, bool? Enabled = null);
