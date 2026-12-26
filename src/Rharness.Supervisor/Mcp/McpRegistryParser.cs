using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Supervisor.Mcp;

/// <summary>
/// Разбор ответов публичного реестра (сверено с живым API 2026-12-26): страница —
/// <c>{"servers":[{"server":{…},"_meta":{…}}],"metadata":{"nextCursor":…,"count":…}}</c>, одна запись —
/// <c>{"server":{…},"_meta":{…}}</c>. Формат <c>server</c> — server.json: <c>name</c> (уникальный id), <c>title</c>,
/// <c>packages[]</c> (<c>registryType</c>, <c>identifier</c>, <c>version</c>, <c>runtimeHint</c>, <c>runtimeArguments</c>,
/// <c>packageArguments</c>, <c>environmentVariables</c>), <c>remotes[]</c> (<c>type</c> streamable-http | sse, <c>url</c>,
/// <c>headers[]</c>). Пакеты с незнакомым registryType (mcpb, nuget,…) пропускаются.
/// </summary>
internal static class McpRegistryParser
{
    public static McpRegistryResult ParsePage(JsonDocument document)
    {
        var root = document.RootElement;
        var entries = Array(root, "servers").Select(item => ParseServer(Object(item, "server") ?? item)).ToArray();
        var next = Object(root, "metadata") is { } metadata ? Text(metadata, "nextCursor") : null;
        return new McpRegistryResult(entries, next);
    }

    public static McpRegistryEntry ParseSingle(JsonDocument document) => ParseServer(Object(document.RootElement, "server") ?? document.RootElement);

    private static McpRegistryEntry ParseServer(JsonElement server)
    {
        var id = Text(server, "name") ?? string.Empty;
        var tags = Array(server, "tags").Select(t => t.ValueKind == JsonValueKind.String ? t.GetString() : null)
            .Where(t => t is not null).Select(t => t!).ToArray();
        return new McpRegistryEntry(
            id,
            Text(server, "title") ?? id,
            Text(server, "description"),
            Object(server, "repository") is { } repository ? new McpRepositoryInfo(Text(repository, "url") ?? string.Empty, Text(repository, "source")) : null,
            Text(server, "version"),
            Items(server, "remotes", ParseRemote) is { Length: > 0 } remotes ? remotes : null,
            Items(server, "packages", ParsePackage) is { Length: > 0 } packages ? packages : null,
            tags is { Length: > 0 } ? tags : null);
    }

    private static McpRegistryRemote? ParseRemote(JsonElement remote) =>
        Text(remote, "url") is { } url
            ? new McpRegistryRemote(Text(remote, "type") ?? "streamable-http", url, Items(remote, "headers", ParseHeader) is { Length: > 0 } headers ? headers : null)
            : null;

    private static McpRegistryHeader? ParseHeader(JsonElement header) =>
        Text(header, "name") is { } name ? new McpRegistryHeader(name, Text(header, "description"), Text(header, "value"), Bool(header, "isSecret"), Bool(header, "isRequired")) : null;

    private static McpRegistryPackage? ParsePackage(JsonElement package)
    {
        var registry = Text(package, "registryType") switch
        {
            "npm" => McpPackageRegistry.Npm,
            "pypi" => McpPackageRegistry.Pypi,
            "oci" => McpPackageRegistry.Oci,
            _ => (McpPackageRegistry?)null,
        };
        return registry is { } kind && Text(package, "identifier") is { } identifier
            ? new McpRegistryPackage(
                kind,
                identifier,
                Text(package, "version"),
                Text(package, "runtimeHint"),
                Items(package, "runtimeArguments", ParseArgument) is { Length: > 0 } runtime ? runtime : null,
                Items(package, "packageArguments", ParseArgument) is { Length: > 0 } args ? args : null,
                Items(package, "environmentVariables", ParseVariable) is { Length: > 0 } variables ? variables : null)
            : null;
    }

    private static McpRegistryArgument? ParseArgument(JsonElement argument) =>
        Text(argument, "type") is { } type
            ? new McpRegistryArgument(
                type,
                Text(argument, "name"),
                Text(argument, "value"),
                Object(argument, "variables") is { } declared
                    ? declared.EnumerateObject().Select(p => ParseVariable(p.Value)).Where(v => v is not null).ToDictionary(v => v!.Name, v => v!)
                    : null)
            : null;

    private static McpRegistryVariable? ParseVariable(JsonElement variable) =>
        Text(variable, "name") is { } name ? new McpRegistryVariable(name, Text(variable, "description"), Text(variable, "format"), Bool(variable, "isSecret")) : null;

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool? Bool(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    private static JsonElement? Object(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    private static JsonElement[] Array(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToArray() : [];

    private static T[] Items<T>(JsonElement element, string name, Func<JsonElement, T?> parse) where T : class =>
        Array(element, name).Select(parse).Where(item => item is not null).Select(item => item!).ToArray();
}
