namespace Rharness.Supervisor.Sessions;

/// <summary>Маркер реплики, поставленной в очередь: им обработчик снимает реплику, если сообщение в харнес не ушло.</summary>
public readonly record struct UserMessageTicket(PendingUserMessage Message);

/// <summary>Реплика человека, ждущая записи в транскрипт.</summary>
public sealed class PendingUserMessage(string text, DateTime at)
{
    public string Text { get; } = text;

    public DateTime At { get; } = at;

    /// <summary>Сообщение не ушло в харнес — насос реплику пропустит.</summary>
    public bool Withdrawn { get; set; }
}

/// <summary>
/// Реплики человека (R0.3b): очередь на запись в транскрипт. Ставит <c>session/start</c> с промптом (конструктор) и
/// <c>session/sendMessage</c>; забирает насос — перед первым событием хода, который реплика вызвала, так что в базе
/// и в канале порядок <c>seq</c> общий с событиями харнеса. Хранится под замком <see cref="ManagedSession._gate"/>.
/// </summary>
public sealed partial class ManagedSession
{
    private readonly Queue<PendingUserMessage> _userMessages = new();

    /// <summary>Реплика в очередь (текст уже проверен на непустоту вызывающим).</summary>
    public UserMessageTicket EnqueueUserMessage(string text, DateTime at)
    {
        lock (_gate)
        {
            var message = new PendingUserMessage(text, at);
            _userMessages.Enqueue(message);
            return new UserMessageTicket(message);
        }
    }

    /// <summary>Сообщение в харнес не ушло (ход отменён) — реплику из транскрипта убираем.</summary>
    public void WithdrawUserMessage(UserMessageTicket ticket)
    {
        lock (_gate)
        {
            ticket.Message.Withdrawn = true;
        }
    }

    /// <summary>Все непогашенные реплики по порядку постановки; очередь после вызова пуста.</summary>
    public IReadOnlyList<PendingUserMessage> DrainUserMessages()
    {
        lock (_gate)
        {
            List<PendingUserMessage> taken = [];
            while (_userMessages.Count > 0)
            {
                var message = _userMessages.Dequeue();
                if (!message.Withdrawn)
                {
                    taken.Add(message);
                }
            }

            return taken;
        }
    }
}
