using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Sessions;
using Rharness.Supervisor.Tests.Accounts;
using CoreProvider = Rharness.Supervisor.Accounts.AccountProvider;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>
/// R0.11a: <c>session/start {harness:"codex"}</c> — тот же SessionManager: установка из каталога (node + bin/codex.js),
/// аккаунт-ключ Codex → CODEX_HOME и ключ в спеке, capabilities и харнес в результате/списке, resume по id нити;
/// codex + anthropic → NOT_SUPPORTED codex:anthropic; не установлен → HARNESS_NOT_INSTALLED.
/// </summary>
public class SessionStartCodexTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static (SessionsTestSetup Sessions, KeyAccountsTestSetup Keys) Setup()
    {
        var sessions = new SessionsTestSetup(keys: new KeyAccountsTestSetup());
        sessions.InstallCodex();
        return (sessions, sessions.Keys!);
    }

    [Fact]
    public async Task Start_АккаунтOpenAi_СпекаCodex_РезультатСписок()
    {
        var (setup, keys) = Setup();
        var account = keys.AddKey(CoreProvider.Openai, harness: "codex");
        var start = setup.Manager.StartAsync(setup.CodexStartParams(account.Id, prompt: "Привет", model: "gpt-5.4") with { PermissionMode = PermissionMode.Plan }, Ct);
        var adapter = await setup.Created.Reader.ReadAsync(Ct);
        adapter.Initialize("gpt-5.4", PermissionMode.Plan, @"C:\work\app");

        var result = await start;

        var spec = adapter.Spec!;
        Assert.Equal(SessionsTestSetup.NodeExecutable, spec.ExePath);
        // каталог теста виртуальный — как раньше node + cli.js; с реальным package.json «bin» запуск идёт через bin/codex.js (HarnessLaunchTests)
        var cliJs = Path.Combine(SessionsTestSetup.Root, "harnesses", "codex", HarnessCatalog.CodexVersion, "node_modules", HarnessCatalog.CodexNpmPackage, "cli.js");
        Assert.Equal([cliJs], spec.Arguments); // без --setting-sources и флагов реестров
        Assert.Equal(@"C:\work\app", spec.WorkingDirectory);
        Assert.Equal("Привет", spec.Prompt);
        Assert.Equal("gpt-5.4", spec.Model);
        Assert.Equal(keys.Paths.CodexHomeDirectory(account.Id), spec.Environment["CODEX_HOME"]);
        Assert.Equal(KeyAccountsTestSetup.Secret, spec.Environment["OPENAI_API_KEY"]);
        Assert.False(spec.Environment.ContainsKey("CLAUDE_CODE_ENABLE_TODO_TOOLS"));
        Assert.StartsWith(Path.GetDirectoryName(SessionsTestSetup.NodeExecutable), spec.Environment["PATH"]);
        Assert.Empty(setup.Accounts.MaterializedFor); // native-провайдер Claude не звали

        Assert.Equal(adapter.Capabilities.Names(), result.Capabilities);
        Assert.Equal(PermissionMode.Plan, result.PermissionMode);
        var session = Assert.Single(setup.Manager.List());
        Assert.Equal("codex", session.Harness);
        Assert.Equal(account.Id, session.AccountId);
    }

    [Fact]
    public async Task Start_АккаунтZai_СпекаСZaiApiKeyИCodexHome()
    {
        var (setup, keys) = Setup();
        var account = keys.AddKey(CoreProvider.Zai, harness: "codex");
        var start = setup.Manager.StartAsync(setup.CodexStartParams(account.Id), Ct);
        var adapter = await setup.Created.Reader.ReadAsync(Ct);
        adapter.Initialize("glm-5.4");
        await start;

        Assert.Equal(KeyAccountsTestSetup.Secret, adapter.Spec!.Environment["ZAI_API_KEY"]);
        Assert.Null(adapter.Spec.Environment["OPENAI_API_KEY"]);
        Assert.True(keys.FileSystem.FileExists(Path.Combine(keys.Paths.CodexHomeDirectory(account.Id), CodexConfig.ConfigFileName)));
    }

    [Fact]
    public async Task Start_АккаунтClaudeСПровайдеромOpenai_КормитCodex()
    {
        // ответ 9: аккаунт = провайдер + ключ; харнес сессии решает, как материализовать
        var (setup, keys) = Setup();
        var account = keys.AddKey(CoreProvider.Openai, harness: "claude");
        var start = setup.Manager.StartAsync(setup.CodexStartParams(account.Id), Ct);
        var adapter = await setup.Created.Reader.ReadAsync(Ct);
        adapter.Initialize();
        await start;

        Assert.Equal(KeyAccountsTestSetup.Secret, adapter.Spec!.Environment["OPENAI_API_KEY"]);
        Assert.False(adapter.Spec.Environment.ContainsKey("ANTHROPIC_AUTH_TOKEN"));
    }

    [Fact]
    public async Task CodexСAnthropic_NotSupportedCodexAnthropic()
    {
        var (setup, keys) = Setup();
        var account = keys.AddKey(CoreProvider.Anthropic, harness: "codex");
        var pending = setup.Manager.StartAsync(setup.CodexStartParams(account.Id), Ct);

        var error = await SessionAssert.ErrorOf(pending);

        Assert.Equal((int)RpcErrorCode.NotSupported, error.Code);
        Assert.Equal("""{"feature":"codex:anthropic"}""", error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task CodexНеУстановлен_HarnessNotInstalled()
    {
        var setup = new SessionsTestSetup(keys: new KeyAccountsTestSetup());
        var account = setup.Keys!.AddKey(CoreProvider.Openai, harness: "codex");

        var error = await SessionAssert.ErrorOf(setup.Manager.StartAsync(setup.CodexStartParams(account.Id), Ct));

        Assert.Equal((int)RpcErrorCode.HarnessNotInstalled, error.Code);
        Assert.Equal("""{"harness":"codex"}""", error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task NativeАккаунтClaudeДляCodex_NotSupportedHarnessCodex()
    {
        var setup = new SessionsTestSetup();
        setup.InstallCodex();

        var error = await SessionAssert.ErrorOf(setup.Manager.StartAsync(setup.CodexStartParams(SessionsTestSetup.OAuthAccountId), Ct));

        Assert.Equal((int)RpcErrorCode.NotSupported, error.Code);
        Assert.Contains("harness:codex", error.Data!.Value.GetRawText());
    }
}
