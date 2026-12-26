using System.Net;
using Rharness.Protocol;
using Rharness.Supervisor.Tests.Accounts;
using static Rharness.Supervisor.Tests.Mcp.McpTestSetup;

namespace Rharness.Supervisor.Tests.Mcp;

/// <summary>
/// Спецификация из записи реестра: oci-пакет → <c>docker run -i --rm</c>, аргументы рантайма до образа, <c>{var}</c>
/// подставляется из env, именованный аргумент с незаполненной переменной пропускается.
/// </summary>
public class McpSpecFromRegistryTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Oci_Docker_АргументыРантайма_ПодстановкаПеременной_БезЗначенияПропуск()
    {
        using var setup = new McpTestSetup(CapturingHttpHandler.Json(HttpStatusCode.OK, GitHubOci));
        var github = await setup.Methods.AddAsync(new McpAddParams("github", RegistryId: "io.github.github/github-mcp-server", RegistryVersion: "2.4.2", Env: new() { ["token"] = "ghp_t0ken0123456789" }), Ct);
        Assert.Equal(
            new[] { "run", "-i", "--rm", "-p", "127.0.0.1:8085:8085", "-e", "GITHUB_OAUTH_CALLBACK_PORT=8085", "-e", "GITHUB_PERSONAL_ACCESS_TOKEN=ghp_t0ken0123456789", "ghcr.io/github/github-mcp-server:2.4.2" },
            github.Args!);
        Assert.Equal(("docker", "…6789"), (github.Command, github.Env!["token"]));

        var noToken = await setup.Methods.AddAsync(new McpAddParams("github2", RegistryId: "io.github.github/github-mcp-server"), Ct);
        Assert.Equal(new[] { "run", "-i", "--rm", "-p", "127.0.0.1:8085:8085", "-e", "GITHUB_OAUTH_CALLBACK_PORT=8085", "ghcr.io/github/github-mcp-server:2.4.2" }, noToken.Args!);
        Assert.Null(noToken.Env);
    }

}
