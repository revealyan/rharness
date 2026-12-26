using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>Типизированные методы по ресурсам: правильный метод и params на проводе, result читается в DTO.</summary>
public class SupervisorClientResourceTests
{
    private static async Task<SupervisorClient> ConnectedAsync(FakeSupervisor supervisor)
    {
        var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        return client;
    }

    private static T Params<T>(RpcMessage request, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(ClientTest.Params(request), typeInfo)!;

    [Fact]
    public async Task Accounts_МетодыИПараметры()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.AccountsDetect, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid"}]}""")));
            s.On(Methods.AccountsValidate, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"status":"valid","checkedAt":"2026-12-21T14:00:00.123Z"}""")));
            s.On(Methods.AccountsLogin, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"loginId":"l_1"}""")));
            s.On(Methods.AccountsList, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"accounts":[]}""")));
        });
        await using var client = await ConnectedAsync(supervisor);

        var accounts = await client.Accounts.DetectAsync("claude", ClientTest.Ct);
        Assert.Equal("claude", Params(supervisor.Request(Methods.AccountsDetect), ProtocolJson.Wire.AccountsDetectParams).Harness);
        var account = Assert.Single(accounts.Accounts);
        Assert.Equal(AccountKind.Native, account.Kind);
        Assert.Equal(AccountSource.Config, account.Source);
        Assert.Equal(AccountStatus.Valid, account.Status);

        var validation = await client.Accounts.ValidateAsync("claude:oauth", ClientTest.Ct);
        Assert.Equal("claude:oauth", Params(supervisor.Request(Methods.AccountsValidate), ProtocolJson.Wire.AccountsValidateParams).AccountId);
        Assert.Equal(AccountStatus.Valid, validation.Status);

        var login = await client.Accounts.LoginAsync("claude", ClientTest.Ct);
        Assert.Equal("l_1", login.LoginId);

        var listed = await client.Accounts.ListAsync(ClientTest.Ct);
        var list = supervisor.Request(Methods.AccountsList);
        Assert.True(ClientTest.SameJson(ClientTest.Element("{}"), ClientTest.Params(list)));
        Assert.Empty(listed.Accounts);
    }

    [Fact]
    public async Task Harnesses_КаталогСтатус_УстановкаСПрогрессомТолькоЭтогоХарнеса()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.HarnessesCatalog, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"harnesses":[{"name":"claude","title":"Claude Code","version":"2.1.354","sizeBytes":123456}]}""")));
            s.On(Methods.HarnessesStatus, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"harnesses":[{"name":"claude","state":"installedOutdated","installedVersion":"2.1.229","path":"C:\\h\\claude.cmd","capabilities":["thinking","usage"]}]}""")));
            s.On(Methods.HarnessesInstall, r =>
            {
                s.Notify("harnesses/installProgress", """{"harness":"codex","phase":"download"}""");
                s.Notify("harnesses/installProgress", """{"harness":"claude","phase":"unpack","receivedBytes":10,"totalBytes":20}""");
                return RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                    """{"harness":{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":[]}}"""));
            });
        });
        await using var client = await ConnectedAsync(supervisor);
        var progress = new RecordingProgress<InstallProgressNotification>();

        var catalog = await client.Harnesses.CatalogAsync(ClientTest.Ct);
        var claude = Assert.Single(catalog.Harnesses);
        Assert.Equal(("claude", "Claude Code", "2.1.354"), (claude.Name, claude.Title, claude.Version));
        Assert.Equal(123456, claude.SizeBytes);

        var status = await client.Harnesses.StatusAsync(ClientTest.Ct);
        Assert.Equal(HarnessState.InstalledOutdated, Assert.Single(status.Harnesses).State);

        var installed = await client.Harnesses.InstallAsync("claude", progress, ClientTest.Ct);
        Assert.Equal(HarnessState.Installed, installed.State);
        Assert.Equal("claude", Params(supervisor.Request(Methods.HarnessesInstall), ProtocolJson.Wire.HarnessesInstallParams).Harness);
        Assert.Equal(InstallPhase.Unpack, Assert.Single(progress.Items).Phase); // codex отфильтрован
    }

    [Fact]
    public async Task Env_Сессии_Апрув()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.EnvDetect, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"tools":[{"name":"git","found":true,"version":"2.53","path":"C:\\git\\git.exe","purpose":"ветки"},{"name":"uv","found":false,"purpose":"python","installHint":"winget install uv"}]}""")));
            s.On(Methods.SessionStart, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"sessionId":"s_1","model":"claude-sonnet-4-5","cwd":"C:\\work\\app","permissionMode":"acceptEdits","capabilities":["thinking"]}""")));
            s.On(Methods.SessionList, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"waiting","waitingForApproval":true,"createdAt":"2026-12-21T14:00:00.123Z"}]}""")));
            s.On(Methods.SessionSendMessage, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.SessionInterrupt, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.SessionClose, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.ApprovalRespond, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
        });
        await using var client = await ConnectedAsync(supervisor);

        var env = await client.Env.DetectAsync(ClientTest.Ct);
        var uv = env.Tools.Single(t => t.Name == "uv");
        Assert.False(uv.Found);
        Assert.Equal("winget install uv", uv.InstallHint);

        var started = await client.Sessions.StartAsync(
            new SessionStartParams("claude", "C:\\work\\app", "claude:oauth", Prompt: "Привет"), ClientTest.Ct);
        Assert.Equal(("claude-sonnet-4-5", PermissionMode.AcceptEdits), (started.Model, started.PermissionMode));
        var spec = supervisor.Request(Methods.SessionStart).Params!.Value.GetRawText();
        Assert.Contains("\"prompt\":\"Привет\"", spec);
        Assert.DoesNotContain("model", spec); // null-поля не пишутся
        Assert.DoesNotContain("permissionMode", spec);

        await client.Sessions.SendMessageAsync("s_1", "ещё", ct: ClientTest.Ct);
        var sent = Params(supervisor.Request(Methods.SessionSendMessage), ProtocolJson.Wire.SessionSendMessageParams);
        Assert.Equal(("s_1", "ещё"), (sent.SessionId, sent.Text));
        await client.Sessions.InterruptAsync("s_1", ClientTest.Ct);
        Assert.Equal("s_1", Params(supervisor.Request(Methods.SessionInterrupt), ProtocolJson.Wire.SessionInterruptParams).SessionId);
        var sessions = await client.Sessions.ListAsync(ct: ClientTest.Ct);
        Assert.Equal(SessionState.Waiting, Assert.Single(sessions.Sessions).State);
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"includeArchived":false}"""), ClientTest.Params(supervisor.Request(Methods.SessionList))));
        Assert.True(Assert.Single(sessions.Sessions).WaitingForApproval);
        await client.Sessions.CloseAsync("s_1", ClientTest.Ct);
        Assert.Equal("s_1", Params(supervisor.Request(Methods.SessionClose), ProtocolJson.Wire.SessionCloseParams).SessionId);

        await client.Approval.RespondAsync("a_01", ApprovalDecision.Deny, ClientTest.Ct);
        var respond = supervisor.Request(Methods.ApprovalRespond);
        Assert.Equal(ApprovalDecision.Deny, Params(respond, ProtocolJson.Wire.ApprovalRespondParams).Decision);
    }

    private sealed class RecordingProgress<T> : IProgress<T>
    {
        public List<T> Items { get; } = [];

        public void Report(T value) => Items.Add(value);
    }
}
