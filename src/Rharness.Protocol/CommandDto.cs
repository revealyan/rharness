namespace Rharness.Protocol;

/// <summary>
/// Как выполняется команда из меню сессии: <c>method</c> — отдельным методом протокола (<c>session/interrupt</c>,
/// <c>session/rename</c>, <c>session/start</c> с <c>resumeSessionId</c>); <c>slash</c — через <c>session/command</c>
/// (харнесу уходит slash-команда как сообщение — <c>/compact</c>, <c>/model</c>; проверено на Claude Code 2.1.229).
/// </summary>
public enum SessionCommandKind { Method, Slash }

/// <summary>Строка меню команд сессии. <see cref="Id"/> — значение <c>command</c> для <c>session/command</c> (только <c>slash</c>).</summary>
/// <param name="Args">Подсказка аргумента (<c>instructions</c>, <c>model</c>); null — без аргумента.</param>
public sealed record SessionCommandInfo(string Id, string Title, SessionCommandKind Kind, string? Args = null);

/// <summary><c>params</c> <c>session/commands</c>: что человек может запустить в сессии, кроме сообщения.</summary>
public sealed record SessionCommandsParams(string SessionId);

/// <summary><c>result</c> <c>session/commands</c>.</summary>
public sealed record SessionCommandsResult(SessionCommandInfo[] Commands);

/// <summary><c>params</c> <c>session/command</c>: команда из списка (<see cref="SessionCommandInfo.Id"/>) с необязательным аргументом.</summary>
public sealed record SessionCommandParams(string SessionId, string Command, string? Args = null);
