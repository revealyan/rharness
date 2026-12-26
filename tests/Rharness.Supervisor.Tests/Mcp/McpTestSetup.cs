using System.Net;
using Rharness.Supervisor.Mcp;
using Rharness.Supervisor.Tests.Accounts;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Mcp;

/// <summary>
/// Блок MCP на фейках: реестр — настоящий SQLite во временном каталоге (пересоздаётся на каждый тест, удаляется после),
/// файл конфига — TestFileSystem в памяти, секреты — FakeSecretStore, публичный реестр — http-заглушка.
/// Часы — управляемые: кэш реестра на 5 минут проверяем без ожидания.
/// </summary>
internal sealed class McpTestSetup : IDisposable
{
    public static readonly string Context7 = """{"server":{"$schema":"https://static.modelcontextprotocol.io/schemas/2025-10-17/server.schema.json","name":"io.github.upstash/context7","title":"Context7","description":"Up-to-date code docs for any prompt","repository":{"url":"https://github.com/upstash/context7","source":"github"},"version":"1.0.0","packages":[{"registryType":"npm","identifier":"@upstash/context7-mcp","version":"1.0.25","transport":{"type":"stdio"},"environmentVariables":[{"description":"API key for authentication","format":"string","isSecret":true,"name":"CONTEXT7_API_KEY"}]}]},"_meta":{"io.modelcontextprotocol.registry/official":{"status":"active"}}}""";

    public static readonly string NotionRemote = """{"server":{"name":"ai.notion.com/mcp","title":"Notion","version":"1.2.0","remotes":[{"type":"sse","url":"https://mcp.notion.com/sse","headers":[{"name":"Authorization","value":"Bearer {token}","isSecret":true}]}]}}""";

    /// <summary>Живая запись GitHub (oci-пакет с аргументами рантайма docker и подстановкой {token}) — как отдал реестр 2026-12-26.</summary>
    public static readonly string GitHubOci = """{"server":{"name":"io.github.github/github-mcp-server","title":"GitHub","version":"2.4.2","packages":[{"registryType":"oci","identifier":"ghcr.io/github/github-mcp-server:2.4.2","runtimeArguments":[{"description":"port","type":"named","name":"-p","value":"127.0.0.1:8085:8085"},{"description":"callback","type":"named","name":"-e","value":"GITHUB_OAUTH_CALLBACK_PORT=8085"},{"description":"PAT","variables":{"token":{"format":"string","isSecret":true,"name":"token"}},"type":"named","name":"-e","value":"GITHUB_PERSONAL_ACCESS_TOKEN={token}"}]}]},"_meta":{}}""";

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "rharness-mcp-" + Guid.NewGuid().ToString("N"));

    public TestFileSystem FileSystem { get; } = new();

    public FakeSecretStore Secrets { get; } = new();

    /// <summary>Заглушка реестра (если CapturingHttpHandler — видно запросы).</summary>
    public HttpMessageHandler Http { get; }

    public DateTimeOffset Now { get; set; } = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    public McpBlock Block { get; }

    public McpMethods Methods => Block.Methods;

    public string ConfigPath => Block.Config.Path;

    public List<CapturedRequest> Requests => ((CapturingHttpHandler)Http).Requests;

    public McpTestSetup(HttpMessageHandler? http = null, TimeSpan? timeout = null)
    {
        Http = http ?? CapturingHttpHandler.Json(HttpStatusCode.OK, """{"servers":[],"metadata":{"count":0}}""");
        Block = new McpBlock(FileSystem, new FakePathProvider(Root), Secrets, () => new HttpClient(Http, disposeHandler: false), timeout, () => Now);
    }

    public string ConfigJson => FileSystem.FileExists(ConfigPath) ? FileSystem.ReadAllText(ConfigPath) : string.Empty;

    public void Dispose()
    {
        Block.Dispose();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // файл ещё держит ОС — не предмет теста
        }
    }

    /// <summary>«Зависший» реестр: не отвечает, пока не отменят запрос — так проверяем таймаут клиента.</summary>
    public sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
