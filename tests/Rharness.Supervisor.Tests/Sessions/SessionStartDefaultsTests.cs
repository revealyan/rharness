using Rharness.Protocol;
using CoreProvider = Rharness.Supervisor.Accounts.AccountProvider;
using CoreStatus = Rharness.Supervisor.Accounts.AccountStatus;
using Rharness.Supervisor.Tests.Accounts;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>R0.8a: session/start без accountId / model берёт базу харнеса; именованный аккаунт материализуется через KeyAccounts, native-провайдер не участвует.</summary>
public class SessionStartDefaultsTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    /// <summary>Старт без чипа «Аккаунт»: accountId = null — супервизор берёт базу.</summary>
    private static async Task<(FakeHarnessAdapter Adapter, SessionStartResult Result)> StartDefaultAsync(SessionsTestSetup setup)
    {
        var start = setup.Manager.StartAsync(setup.StartParams() with { AccountId = null }, Ct);
        var adapter = await setup.Created.Reader.ReadAsync(Ct);
        adapter.Initialize();
        return (adapter, await start);
    }

    /// <summary>Сессии с подключённым блоком именованных аккаунтов (магазин, секреты, база — фейки).</summary>
    private static (SessionsTestSetup Sessions, KeyAccountsTestSetup Keys) Setup()
    {
        var sessions = new SessionsTestSetup(keys: new KeyAccountsTestSetup());
        return (sessions, sessions.Keys!);
    }

    [Fact]
    public async Task БезAccountIdИModel_БазаХарнеса_ФейковыйАдаптерВидитEnvКлюча()
    {
        var (setup, keys) = Setup();
        var zai = keys.AddKey(CoreProvider.Zai);
        keys.Defaults.Set("claude", zai.Id, "glm-4.6");

        var (adapter, _) = await StartDefaultAsync(setup);

        var spec = adapter.Spec!;
        Assert.Equal(KeyAccountsTestSetup.Secret, spec.Environment["ANTHROPIC_AUTH_TOKEN"]);
        Assert.Null(spec.Environment["ANTHROPIC_API_KEY"]);
        Assert.Equal("https://api.z.ai/api/anthropic", spec.Environment["ANTHROPIC_BASE_URL"]);
        Assert.Equal(keys.Paths.ConfigDirectory(zai.Id), spec.Environment["CLAUDE_CONFIG_DIR"]);
        Assert.True(keys.FileSystem.DirectoryExists(keys.Paths.ConfigDirectory(zai.Id))); // каталог создан материализатором
        Assert.Equal("glm-4.6", spec.Model);
        Assert.Equal(zai.Id, setup.Manager.List().Single().AccountId);
        Assert.Empty(setup.Accounts.MaterializedFor); // native-провайдер харнеса не звали
    }

    [Fact]
    public async Task БезModel_МодельИзБазы_AccountIdЯвный()
    {
        var (setup, keys) = Setup();
        keys.Defaults.Set("claude", "acc_other", "glm-x");

        var (adapter, _) = await setup.StartAsync(ct: Ct); // StartParams — native OAuth явно

        Assert.Equal("glm-x", adapter.Spec!.Model);
        Assert.Equal(new[] { SessionsTestSetup.OAuthAccountId }, setup.Accounts.MaterializedFor.Select(a => a.Id).ToArray()); // native — как раньше
    }

    [Fact]
    public async Task ЯвнаяМодель_БазуНеТрогает()
    {
        var (setup, keys) = Setup();
        keys.Defaults.Set("claude", keys.AddKey(CoreProvider.Anthropic).Id, "glm-4.6");

        var (_, result) = await setup.StartAsync(ct: Ct);

        Assert.Equal(SessionsTestSetup.OAuthAccountId, setup.Accounts.MaterializedFor.Single().Id);
        Assert.Equal("glm-test", result.Model); // модель харнеса из init: спека без модели — база не подставилась, accountId явный
    }

    [Fact]
    public async Task БезAccountIdИБезБазы_InvalidParams()
    {
        var (setup, keys) = Setup();
        var parms = setup.StartParams() with { AccountId = null };

        var error = await SessionAssert.ErrorOf(setup.Manager.StartAsync(parms, Ct));

        Assert.Equal((int)RpcErrorCode.InvalidParams, error.Code);
        Assert.Contains("\"field\":\"accountId\"", error.Data!.Value.GetRawText());
    }

    [Fact]
    public async Task ИменованныйАккаунтПоИд_Явно_Anthropic_КлючВApiKey()
    {
        var (setup, keys) = Setup();
        var anthropic = keys.AddKey(CoreProvider.Anthropic);

        var (adapter, _) = await setup.StartAsync(ct: Ct, accountId: anthropic.Id);

        Assert.Equal(KeyAccountsTestSetup.Secret, adapter.Spec!.Environment["ANTHROPIC_API_KEY"]);
        Assert.Null(adapter.Spec.Environment["ANTHROPIC_AUTH_TOKEN"]);
        Assert.Null(adapter.Spec.Environment["ANTHROPIC_BASE_URL"]);
        Assert.Equal(anthropic.Id, setup.Manager.List().Single().AccountId);
        Assert.Empty(setup.Accounts.MaterializedFor);
    }

    [Fact]
    public async Task ИменованныйАккаунтПротух_AccountInvalid_КлючПропал_AccountNotFound()
    {
        var (setup, keys) = Setup();
        var stale = keys.AddKey(CoreProvider.Zai);
        keys.Store.Update(stale with { Status = CoreStatus.Invalid, LastError = "Ключ отклонён (HTTP 401)." });
        var parms = setup.StartParams() with { AccountId = stale.Id };

        var invalid = await SessionAssert.ErrorOf(setup.Manager.StartAsync(parms, Ct));
        Assert.Equal((int)RpcErrorCode.AccountInvalid, invalid.Code);
        Assert.Contains("Ключ отклонён (HTTP 401).", invalid.Data!.Value.GetRawText());

        keys.Store.Update(stale with { Status = CoreStatus.Unknown });
        keys.Secrets.Delete(stale.Id);
        var gone = await SessionAssert.ErrorOf(setup.Manager.StartAsync(parms, Ct));
        Assert.Equal((int)RpcErrorCode.AccountNotFound, gone.Code);
        Assert.Contains("\"accountId\":\"" + stale.Id, gone.Data!.Value.GetRawText());
        Assert.False(setup.Created.Reader.TryRead(out _)); // до адаптера не дошло
    }
}
