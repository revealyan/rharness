using Rharness.Adapters.Claude;
using Rharness.Protocol;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Accounts;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// R0.8b: материализация MCP и навыков в аргументы запуска — <c>--mcp-config</c> и <c>--add-dir</c> идут после
/// <c>--setting-sources project</c> и до <c>-p</c>; <c>--strict-mcp-config</c> не ставим; без включённого — флагов нет.
/// </summary>
public class RunSpecBuilderTests
{
    private static readonly HarnessLaunch Launch = new(@"C:\tools\claude.exe", ["cli.js"]);

    [Fact]
    public void ДополнительныеФлаги_ПослеМашинногоРежима_ДоМинусP_БезНих_Ничего()
    {
        var environment = new FakeEnvironmentProvider();
        var parms = new SessionStartParams("claude", @"C:\work\app", null);
        var env = new Dictionary<string, string?>();
        var plain = new RunSpecBuilder(environment).Build("s1", parms, Launch, env);
        Assert.Equal(["cli.js", "--setting-sources", "project"], plain.Arguments);

        string? config = null, skills = null;
        var builder = new RunSpecBuilder(environment, _ => [.. Flag(config, "--mcp-config"), .. Flag(skills, "--add-dir")]); // харнес в фабрике — Claude, см. Codex ниже
        Assert.Equal(plain.Arguments, builder.Build("s2", parms, Launch, env).Arguments); // реестры пусты — флагов нет

        config = @"C:\data\mcp\config.json";
        skills = @"C:\data\skills";
        var both = builder.Build("s3", parms, Launch, env);
        Assert.Equal(["cli.js", "--setting-sources", "project", "--mcp-config", @"C:\data\mcp\config.json", "--add-dir", @"C:\data\skills"], both.Arguments);
        var command = ClaudeCommandLine.Build(both.Arguments, both, streamPartialMessages: false).ToArray();
        Assert.True(Array.IndexOf(command, "--mcp-config") > Array.IndexOf(command, "--setting-sources"));
        Assert.True(Array.IndexOf(command, "--mcp-config") < Array.IndexOf(command, "-p"));
        Assert.DoesNotContain("--strict-mcp-config", command);

        skills = null; // навыки выключены — остаётся только конфиг MCP
        Assert.Equal(["cli.js", "--setting-sources", "project", "--mcp-config", config], builder.Build("s4", parms, Launch, env).Arguments);
    }

    [Fact]
    public void Codex_СпекаБезФлаговClaude_ТолькоАргументыЗапускаИОбщаяБаза()
    {
        var environment = new FakeEnvironmentProvider();
        var parms = new SessionStartParams("codex", @"C:\work\app", null) with { Model = "gpt-5.4", PermissionMode = PermissionMode.Plan };
        var launch = new HarnessLaunch(@"C:\runtime\node.exe", [@"C:\harness\codex.js"], @"C:\runtime");
        string? config = @"C:\data\mcp\config.json";
        // флаги реестров — только Claude: фабрика получает харнес и для Codex их не даёт
        var builder = new RunSpecBuilder(environment, harness => harness == "claude" ? Flag(config, "--mcp-config") : []);
        var account = new Dictionary<string, string?> { ["CODEX_HOME"] = @"C:\data\accounts\acc_1\codex", ["OPENAI_API_KEY"] = "sk-x" };

        var spec = builder.Build("s1", parms, launch, account);

        Assert.Equal([@"C:\harness\codex.js"], spec.Arguments); // адаптер допишет app-server
        Assert.Equal(@"C:\runtime\node.exe", spec.ExePath);
        Assert.Equal(@"C:\runtime", spec.Environment["PATH"]); // приватный Node — в PATH
        Assert.Equal("1", spec.Environment["DISABLE_AUTOUPDATER"]);
        Assert.False(spec.Environment.ContainsKey("CLAUDE_CODE_ENABLE_TODO_TOOLS"));
        Assert.False(spec.Environment.ContainsKey("CLAUDE_CONFIG_DIR"));
        Assert.Equal((@"C:\data\accounts\acc_1\codex", "sk-x"), (spec.Environment["CODEX_HOME"], spec.Environment["OPENAI_API_KEY"]));
        Assert.Equal(("gpt-5.4", PermissionMode.Plan), (spec.Model, spec.PermissionMode));
    }

    private static string[] Flag(string? path, string flag) => path is null ? [] : [flag, path];
}
