using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Supervisor.Sessions;

/// <summary><c>session/sendMessage</c> (R0.4): текст с вложениями; ход идёт — реплика в очередь отправки и уйдёт харнесу после <c>turnEnd</c>.</summary>
public sealed partial class SessionManager
{
    /// <summary>
    /// Одно сообщение — один ход. Ход свободен — уходит харнесу сразу; ход идёт — становится в очередь (features 1.19) и уходит
    /// после <c>turnEnd</c>; <c>session/interrupt</c> возвращает её в инпут (1.18). Умерла → <c>PROCESS_DIED</c>. Вложения
    /// проверяются до хода: лимиты канала (-32602 <c>tooLarge</c>) и что харнес примет (-32602 <c>unsupportedAttachment</c>).
    /// Сессия без имени (стартовала без промпта) получает его из первого сообщения — в памяти и в хранилище.
    /// </summary>
    public async Task<EmptyResult> SendMessageAsync(SessionSendMessageParams parms, CancellationToken ct)
    {
        var session = Find(parms.SessionId);
        if (string.IsNullOrEmpty(parms.Text) && parms.Attachments is not { Length: > 0 })
        {
            throw SessionErrors.Missing("text");
        }

        CheckAttachments(parms.Attachments, session.Adapter);
        if (session.Title is null && SessionTitles.FromPrompt(parms.Text) is { } title)
        {
            session.Title = title;
            store.SetTitle(session.SessionId, title);
        }

        var entry = await SendToHarnessAsync(session, new UserInput(parms.Text, parms.Attachments), DateTime.UtcNow, ct);
        return entry.Access == SendAccess.Died ? throw Died(session) : new EmptyResult(); // Queued: насос отправит после turnEnd, Esc вернёт
    }

    /// <summary>
    /// Реплика харнесу (без логики имени — её ведёт <see cref="SendMessageAsync"/>, а перенос шлёт промпт-саммари безымянной
    /// старой сессии): ход свободен — уходит сейчас; идёт — в очередь отправки; умерла → <see cref="SendAccess.Died"/>.
    /// Не ушло в харнес — ход откатан, реплика снята из транскрипта.
    /// </summary>
    private async Task<SendEntry> SendToHarnessAsync(ManagedSession session, UserInput input, DateTime at, CancellationToken ct)
    {
        var entry = session.EnterSend(input, at);
        if (entry.Access != SendAccess.Sent)
        {
            return entry;
        }

        // реплика человека — в транскрипт (база + канал) перед первым событием хода; не ушло в харнес — снимается
        try
        {
            await session.Adapter.SendMessageAsync(input, ct);
        }
        catch
        {
            session.TurnAborted();
            session.WithdrawUserMessage(entry.Ticket!.Value);
            throw;
        }

        return entry;
    }

    /// <summary>Вложения: лимиты канала (10 МБ файл, 25 МБ суммарно, base64) и поддержка харнесом → -32602 <c>{field: "attachments", reason, name?}</c>.</summary>
    private static void CheckAttachments(Attachment[]? attachments, IHarnessAdapter adapter)
    {
        if (AttachmentLimits.Check(attachments, out _) is { } reason)
        {
            throw SessionErrors.Attachments(reason, null);
        }

        try
        {
            adapter.CheckAttachments(attachments);
        }
        catch (HarnessAttachmentException e)
        {
            throw SessionErrors.Attachments(e.Reason, e.Name);
        }
    }
}
