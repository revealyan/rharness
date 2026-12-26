using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Mcp;

/// <summary>
/// Спецификации серверов: проверка ручной (<c>-32602</c> по полю, <c>-32042</c> для негодного транспорта), сборка из записи
/// реестра (<c>packages[0]</c>: npm → <c>npx -y name@version</c>, pypi → <c>uvx name==version</c>, oci → <c>docker run -i --rm</c>;
/// иначе <c>remotes[0]</c> — http/sse) и запись в конфиг Claude Code (<c>mcpServers</c>: stdio — command/args/env,
/// удалённый — обязательный <c>type</c> и url/headers).
/// </summary>
internal static class McpSpecFactory
{
    private static readonly Regex Placeholder = new(@"\{([A-Za-z0-9_]+)\}", RegexOptions.Compiled);

    public static McpSpecDocument Manual(string name, McpServerSpec spec)
    {
        switch (spec.Transport)
        {
            case McpTransport.Stdio:
                if (string.IsNullOrWhiteSpace(spec.Command))
                {
                    throw new RpcException(HostErrors.InvalidParams("spec.command", "missing"));
                }

                break;
            case McpTransport.Http:
            case McpTransport.Sse:
                if (string.IsNullOrWhiteSpace(spec.Url))
                {
                    throw new RpcException(HostErrors.InvalidParams("spec.url", "missing"));
                }

                if (!Uri.TryCreate(spec.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
                {
                    throw new RpcException(HostErrors.InvalidParams("spec.url", "invalid"));
                }

                break;
            default:
                throw RegistryErrors.InvalidSpec("unsupportedTransport", "spec.transport", spec.Transport.ToString());
        }

        return new McpSpecDocument(spec.Transport, McpSource.Manual, spec.Command, spec.Args?.ToArray(), spec.Url);
    }

    public static (McpSpecDocument Spec, McpSecretBlob Secrets) FromRegistry(McpRegistryEntry entry, Dictionary<string, string>? env, Dictionary<string, string>? headers)
    {
        var secrets = new McpSecretBlob(env, headers);
        if (entry.Packages is { Count: > 0 } packages)
        {
            var package = packages[0];
            var packageId = package.Version is { Length: > 0 } version ? package.Registry switch
            {
                McpPackageRegistry.Npm => $"{package.Name}@{version}",
                McpPackageRegistry.Pypi => $"{package.Name}=={version}",
                _ => package.Name,
            } : package.Name;
            var packageArguments = Expand(package.PackageArguments, env);
            // docker: аргументы рантайма — до образца, аргументы пакета — после; у npm/pypi аргументы рантайма не бывает
            (string Command, string[] Args) launch = package.Registry switch
            {
                McpPackageRegistry.Npm => ("npx", ["-y", packageId, .. packageArguments]),
                McpPackageRegistry.Pypi => ("uvx", [packageId, .. packageArguments]),
                McpPackageRegistry.Oci => ("docker", ["run", "-i", "--rm", .. Expand(package.RuntimeArguments, env), packageId, .. packageArguments]),
                _ => throw RegistryErrors.InvalidSpec("unsupportedPackageRegistry", detail: package.Registry.ToString()),
            };
            return (new McpSpecDocument(McpTransport.Stdio, McpSource.Registry, launch.Command, launch.Args, RegistryId: entry.Id, RegistryVersion: entry.Version), secrets);
        }

        if (entry.Remotes is { Count: > 0 } remotes && remotes[0] is { } remote)
        {
            var transport = remote.Type.Equals("sse", StringComparison.OrdinalIgnoreCase) ? McpTransport.Sse : McpTransport.Http;
            return (new McpSpecDocument(transport, McpSource.Registry, Url: remote.Url, RegistryId: entry.Id, RegistryVersion: entry.Version), secrets);
        }

        throw RegistryErrors.InvalidSpec("noTransport", detail: entry.Id);
    }

    /// <summary>Аргументы пакета/рантайма: именованные — <c>name value</c>, позиционные — <c>value</c>; <c>{var}</c> подставляется из env; именованный аргумент с незаполненной переменной пропускается.</summary>
    internal static string[] Expand(IReadOnlyList<McpRegistryArgument>? arguments, Dictionary<string, string>? env)
    {
        List<string> result = [];
        foreach (var argument in arguments ?? [])
        {
            if (argument.Value is null)
            {
                continue;
            }

            var value = Fill(argument.Value, env);
            if (argument.Variables is { Count: > 0 } && value.Contains('{'))
            {
                continue; // переменная без значения — аргумент лишён смысла (например, токен не задан)
            }

            if (argument.Type == "named" && argument.Name is { } name)
            {
                result.Add(name);
            }

            result.Add(value);
        }

        return result.ToArray();
    }

    private static string Fill(string value, Dictionary<string, string>? env) =>
        Placeholder.Replace(value, match => env is not null && env.TryGetValue(match.Groups[1].Value, out var filled) ? filled : match.Value);

    /// <summary>Запись <c>mcpServers[name]</c> для <c>--mcp-config</c>: stdio — command/args/env; удалённый — type (иначе Claude Code пропускет запись), url, headers.</summary>
    public static JsonObject ToConfig(McpSpecDocument spec, McpSecretBlob secrets)
    {
        var entry = new JsonObject();
        if (spec.Transport == McpTransport.Stdio)
        {
            entry["command"] = spec.Command;
            if (spec.Args is { Length: > 0 } args)
            {
                entry["args"] = new JsonArray(args.Select(a => (JsonNode?)a).ToArray());
            }

            if (secrets.Env is { Count: > 0 } env)
            {
                entry["env"] = new JsonObject(env.Select(pair => new KeyValuePair<string, JsonNode?>(pair.Key, pair.Value)));
            }
        }
        else
        {
            entry["type"] = spec.Transport == McpTransport.Sse ? "sse" : "http";
            entry["url"] = spec.Url;
            if (secrets.Headers is { Count: > 0 } headers)
            {
                entry["headers"] = new JsonObject(headers.Select(pair => new KeyValuePair<string, JsonNode?>(pair.Key, pair.Value)));
            }
        }

        return entry;
    }
}
