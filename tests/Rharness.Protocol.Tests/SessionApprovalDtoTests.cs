using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>session/* и approval/* — формы разделов 3 и 5 docs/protocol.md.</summary>
public class SessionApprovalDtoTests
{
    [Fact]
    public void SessionStartParams_КруговойПроход()
    {
        // спека запуска из раздела 3 — все чипы, кроме необязательных
        Json.RoundtripIsEquivalent(
            """{"harness":"claude","projectPath":"C:\\work\\app","accountId":"claude:oauth","model":"claude-sonnet-4-5","permissionMode":"default","prompt":"Привет"}""",
            ProtocolJson.Wire.SessionStartParams);

        // минимум + развилка 8 (branch/worktree → NOT_SUPPORTED в сборке 1)
        var minimal = JsonSerializer.Deserialize("""{"harness":"claude","projectPath":"C:\\work\\app","accountId":"claude:oauth","worktree":"wt-1"}""", ProtocolJson.Wire.SessionStartParams)!;
        Assert.Null(minimal.Model);
        Assert.Null(minimal.PermissionMode);
        Assert.Null(minimal.Prompt);
        Assert.Equal("wt-1", minimal.Worktree);
        Json.AssertEquivalent("""{"harness":"claude","projectPath":"C:\\work\\app","accountId":"claude:oauth","worktree":"wt-1"}""", JsonSerializer.Serialize(minimal, ProtocolJson.Wire.SessionStartParams));
    }

    [Fact]
    public void SessionStartResult_КруговойПроход() =>
        Json.RoundtripIsEquivalent(
            """{"sessionId":"s_7f3a","model":"claude-sonnet-4-5","cwd":"C:\\work\\app","permissionMode":"default","capabilities":["thinking","usage","fileEdit","command","approval","interrupt"]}""",
            ProtocolJson.Wire.SessionStartResult);

    [Fact]
    public void SessionParams_КруговойПроход()
    {
        Json.RoundtripIsEquivalent("""{"sessionId":"s_7f3a","text":"Привет"}""", ProtocolJson.Wire.SessionSendMessageParams);
        Json.RoundtripIsEquivalent("""{"sessionId":"s_7f3a"}""", ProtocolJson.Wire.SessionInterruptParams);
        Json.RoundtripIsEquivalent("""{"sessionId":"s_7f3a"}""", ProtocolJson.Wire.SessionCloseParams);
        Json.RoundtripIsEquivalent("""{}""", ProtocolJson.Wire.EmptyResult);
    }

    [Fact]
    public void SessionListResult_КруговойПроход()
    {
        Json.RoundtripIsEquivalent(
            """{"sessions":[{"sessionId":"s_7f3a","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"claude-sonnet-4-5","state":"waiting","pid":4242,"lastEventAt":"2026-12-21T14:00:31.000Z","waitingForApproval":true,"createdAt":"2026-12-21T13:59:00.000Z"}]}""",
            ProtocolJson.Wire.SessionListResult);

        var idle = JsonSerializer.Deserialize(
            """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":null,"state":"idle","pid":null,"lastEventAt":null,"waitingForApproval":false,"createdAt":"2026-12-21T13:59:00.000Z"}]}""",
            ProtocolJson.Wire.SessionListResult)!;
        Assert.Equal(SessionState.Idle, idle.Sessions[0].State);
        Assert.False(idle.Sessions[0].WaitingForApproval);
        Json.AssertEquivalent(
            """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"idle","waitingForApproval":false,"createdAt":"2026-12-21T13:59:00.000Z"}]}""",
            JsonSerializer.Serialize(idle, ProtocolJson.Wire.SessionListResult));
    }

    [Fact]
    public void Approval_КруговойПроход()
    {
        // запрос прав и ответ — раздел 5
        Json.RoundtripIsEquivalent(
            """{"approvalId":"a_01","sessionId":"s_7f3a","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","timeoutMs":300000}""",
            ProtocolJson.Wire.ApprovalRequestParams);
        Json.RoundtripIsEquivalent("""{"approvalId":"a_01","decision":"allowForSession"}""", ProtocolJson.Wire.ApprovalRespondParams);

        foreach (var decision in new[] { "allow", "deny", "allowAlways" })
        {
            Json.RoundtripIsEquivalent($$"""{"approvalId":"a_01","decision":"{{decision}}"}""", ProtocolJson.Wire.ApprovalRespondParams);
        }
    }
}
