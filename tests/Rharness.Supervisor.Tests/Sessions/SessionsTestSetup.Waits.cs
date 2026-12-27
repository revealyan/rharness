using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Tests.Host;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Ожидания тестов Sessions: кадры канала по порядку, события сессии, исходящие запросы, условие с таймаутом.</summary>
internal sealed partial class SessionsTestSetup
{
    /// <summary>Насос пишет в канал асинхронно — ждём, пока накопится <paramref name="count"/> событий сессии.</summary>
    public async Task<List<SessionEvent>> WaitForEventsAsync(int count, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (Events().Count < count)
        {
            await Task.Delay(10, timeout.Token);
        }

        return Events();
    }

    /// <summary>Кадры, у которых есть id с method — исходящие запросы супервизора (approval/request).</summary>
    public List<RpcMessage> Requests() => Frames().Where(f => f.Id is not null && f.Method is not null).ToList();

    /// <summary>R0.5c: уведомления <c>session/renamed</c> по порядку — от модели (ai) и ручные (manual).</summary>
    public List<SessionRenamedNotification> Renamed() =>
        Frames().Where(f => f.Method == Methods.SessionRenamed)
            .Select(f => (SessionRenamedNotification)f.Params!.Value.Deserialize(ProtocolJson.Wire.SessionRenamedNotification)!)
            .ToList();

    /// <summary>Ждёт условие (брокер и насос работают асинхронно): 5 с, иначе отмена.</summary>
    public async Task WaitUntilAsync(Func<bool> condition, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    /// <summary>Событие апрува с заданным id и инструментом (input — фиксированный объект).</summary>
    public static ApprovalEvent Approval(string sessionId, string id, string tool, ApprovalStatus status, ApprovalDecision? decision = null, ApprovalReason? reason = null) =>
        new(sessionId, 0, default, id, tool, HostTest.Element("""{"command":"dotnet test"}"""), "Запустить команду: dotnet test", status, decision, reason);
}
