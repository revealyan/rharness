using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Помощники SessionsTestSetup: заготовка события апрува, старт с ожиданием адаптера и init.</summary>
internal sealed partial class SessionsTestSetup
{
    /// <summary>Событие апрува с заданным id и инструментом (input — фиксированный объект).</summary>
    public static ApprovalEvent Approval(string sessionId, string id, string tool, ApprovalStatus status, ApprovalDecision? decision = null, ApprovalReason? reason = null) =>
        new(sessionId, 0, default, id, tool, HostTest.Element("""{"command":"dotnet test"}"""), "Запустить команду: dotnet test", status, decision, reason);

    /// <summary>Старт с ожиданием адаптера и init: то, что делает настоящий харнес сразу после запуска.</summary>
    public async Task<(FakeHarnessAdapter Adapter, SessionStartResult Result)> StartAsync(string? prompt = null, CancellationToken ct = default, string? accountId = null)
    {
        var (adapter, start) = await StartPending(prompt, ct, accountId);
        adapter.Initialize();
        return (adapter, await start);
    }

    /// <summary>Старт запущен, адаптер создан, init ещё не подан.</summary>
    public async Task<(FakeHarnessAdapter Adapter, Task<SessionStartResult> Start)> StartPending(string? prompt = null, CancellationToken ct = default, string? accountId = null)
    {
        var parms = StartParams(prompt);
        var start = Manager.StartAsync(accountId is null ? parms : parms with { AccountId = accountId }, ct);
        return (await Created.Reader.ReadAsync(ct), start);
    }
}
