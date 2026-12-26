using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Меню команд сессии (features 3.10, R0.6): что человек может запустить, кроме сообщения. <c>method</c>-команды
/// выполняются своими методами протокола (<c>session/interrupt</c>, <c>session/rename</c>, <c>session/start</c> с
/// <c>resumeSessionId</c>); <c>slash</c>-команды уходят харнесу сообщением (<c>session/command</c>) — Claude Code
/// 2.1.229 исполняет их сам, без модели (проверено живьём): <c>/compact</c> → <c>compactBoundary</c>, <c>/context</c>,
/// <c>/cost</c>, <c>/model [name]</c> (последняя меняет модель харнеса — приходит init с ней; модель в нашем
/// <c>session/list</c> пока не обновляется). <c>/clear</c> не включён: новая сессия — действие оболочки.
/// </summary>
public static class SessionCommands
{
    public const string Interrupt = "interrupt";

    public const string Compact = "compact";

    public const string Context = "context";

    public const string Cost = "cost";

    public const string Model = "model";

    public const string Rename = "rename";

    public const string Resume = "resume";

    /// <summary>Команды по возможностям адаптера, в порядке меню.</summary>
    public static SessionCommandInfo[] For(Capabilities caps)
    {
        List<SessionCommandInfo> commands = [];
        if (caps.Interrupt)
        {
            commands.Add(new(Interrupt, "Прервать", SessionCommandKind.Method));
        }

        if (caps.SlashCommands)
        {
            commands.Add(new(Compact, "Сжать контекст", SessionCommandKind.Slash, "instructions"));
            commands.Add(new(Context, "Контекст", SessionCommandKind.Slash));
            commands.Add(new(Cost, "Стоимость", SessionCommandKind.Slash));
            commands.Add(new(Model, "Модель", SessionCommandKind.Slash, "model"));
        }

        commands.Add(new(Rename, "Переименовать", SessionCommandKind.Method));
        if (caps.Resume)
        {
            commands.Add(new(Resume, "Продолжить", SessionCommandKind.Method));
        }

        return commands.ToArray();
    }

    public static string[] Ids(Capabilities caps) => For(caps).Select(c => c.Id).ToArray();
}

/// <summary><c>session/commands</c> и <c>session/command</c> (раздел 3 протокола).</summary>
public sealed partial class SessionManager
{
    /// <summary>Аргумент slash-команды — не больше двух тысяч символов: инструкции <c>/compact</c> длинче не бывают.</summary>
    public const int MaxCommandArgsLength = 2000;

    public Task<SessionCommandsResult> CommandsAsync(SessionCommandsParams parms, CancellationToken ct) =>
        Guard(() => Task.FromResult(new SessionCommandsResult(SessionCommands.For(Find(parms.SessionId).Adapter.Capabilities))));

    /// <summary>
    /// <c>interrupt</c> — то же, что <c>session/interrupt</c>; <c>rename</c>/<c>resume</c> — только через свои методы
    /// (NOT_SUPPORTED с именем); slash-команда — из списка сессии, иначе -32602; харнес без <c>slashCommands</c> → NOT_SUPPORTED.
    /// Команда идёт как сообщение: один ход (<c>SESSION_BUSY</c>, если ход уже идёт), ответ — событиями.
    /// </summary>
    public async Task<EmptyResult> CommandAsync(SessionCommandParams parms, CancellationToken ct)
    {
        var session = Find(parms.SessionId);
        var command = SessionErrors.Require(parms.Command, "command");
        var args = (parms.Args ?? string.Empty).Trim();
        if (args.Length > MaxCommandArgsLength)
        {
            throw new RpcException(HostErrors.InvalidParams("args", "tooLong"));
        }

        switch (command)
        {
            case SessionCommands.Interrupt:
                return await InterruptAsync(new SessionInterruptParams(parms.SessionId), ct);
            case SessionCommands.Rename or SessionCommands.Resume:
                throw SessionErrors.NotSupported("command:" + command);
        }

        var caps = session.Adapter.Capabilities;
        if (!caps.SlashCommands)
        {
            throw SessionErrors.NotSupported(Capabilities.SlashCommandsCap); // харнес не исполняет slash-команды из stdin
        }

        var slash = SessionCommands.For(caps).FirstOrDefault(c => c.Id == command && c.Kind == SessionCommandKind.Slash)
            ?? throw new RpcException(HostErrors.InvalidParams("command", "unknown"));
        await SendAsTurnAsync(session, "/" + slash.Id + (args.Length > 0 ? " " + args : ""), ct);
        return new EmptyResult();
    }

    /// <summary>Как sendMessage, но без имени сессии из текста: ход начался → сообщение в харнес; не ушло — ход откатан.</summary>
    private async Task SendAsTurnAsync(ManagedSession session, string text, CancellationToken ct)
    {
        switch (session.EnterTurn())
        {
            case SessionAccess.Died:
                throw Died(session);
            case SessionAccess.Busy:
                throw SessionErrors.SessionBusy(session.SessionId);
        }

        try
        {
            await session.Adapter.SendMessageAsync(new UserInput(text), ct);
        }
        catch
        {
            session.TurnAborted();
            throw;
        }
    }
}
