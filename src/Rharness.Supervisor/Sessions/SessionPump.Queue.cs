using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Насос и очередь отправки (R0.4): после <c>turnEnd</c> первая ожидающая реплика уходит харнесу — начинается новый ход,
/// реплика попадает в транскрипт перед его первым событием; при смерти сессии ожидающие возвращаются человеку
/// уведомлениями <c>session/userMessageReturned</c> — до <c>processState</c>/<c>sessionEnd</c>, которые должны остаться последними.
/// </summary>
public static partial class SessionPump
{
    private static async Task FlushPendingAsync(ManagedSession session, OutboundCalls outbound)
    {
        if (session.TakePendingForSend() is not { } next)
        {
            return;
        }

        try
        {
            await session.Adapter.SendMessageAsync(next.Input, CancellationToken.None);
            session.SentToHarness(next.Input, next.At); // в транскрипт — только реально ушедшее
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // харнес не принял (умирает) — ход откатан, реплика назад человеку
            session.TurnAborted();
            await ReturnAsync(outbound, session.SessionId, next.Input);
        }
    }

    private static async Task ReturnPendingAsync(ManagedSession session, OutboundCalls outbound)
    {
        foreach (var (input, _) in session.ReturnPending())
        {
            await ReturnAsync(outbound, session.SessionId, input);
        }
    }

    private static Task ReturnAsync(OutboundCalls outbound, string sessionId, UserInput input) =>
        outbound.NotifyUserMessageReturnedAsync(
            new UserMessageReturnedNotification(sessionId, input.Text, AttachmentInfo.FromAll(input.Attachments)), CancellationToken.None);
}
