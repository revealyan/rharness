namespace Rharness.Protocol;

/// <summary>Режим прав харнеса — чип композера <c>permissionMode</c>; нет — <see cref="Default"/>.</summary>
public enum PermissionMode { Default, AcceptEdits, Plan, BypassPermissions }

/// <summary>Состояние сессии в <see cref="SessionInfo"/>; <see cref="Waiting"/> — есть ожидающий апрув.</summary>
public enum SessionState { Idle, Running, Waiting, Exited }

/// <summary><c>params</c> запроса <c>session/start</c> — ряд чипов композера (docs/protocol.md, раздел 3).</summary>
/// <param name="Harness">Имя из <c>harnesses/catalog</c>.</param>
/// <param name="ProjectPath">Абсолютный путь к папке проекта; становится cwd харнеса.</param>
/// <param name="AccountId">Из <c>accounts/list</c>; статус invalid → -32008. null — база харнеса (<c>defaults/get</c>); её нет → -32602.</param>
/// <param name="Model">Имя модели, как его понимает харнес; null — база харнеса, её нет — дефолт харнеса.</param>
/// <param name="PermissionMode">null — <see cref="PermissionMode.Default"/>.</param>
/// <param name="Prompt">Первый ход; отправляется, когда харнес инициализирован.</param>
/// <param name="Branch">Развилка 8: в сборке 1 любое не-null значение → -32014.</param>
/// <param name="Worktree">Развилка 8: в сборке 1 любое не-null значение → -32014.</param>
public sealed record SessionStartParams(
    string Harness,
    string ProjectPath,
    string? AccountId,
    string? Model = null,
    PermissionMode? PermissionMode = null,
    string? Prompt = null,
    string? Branch = null,
    string? Worktree = null);

/// <summary><c>result</c> запроса <c>session/start</c> — отвечается после init-сообщения харнеса, поэтому модель и права известны.</summary>
public sealed record SessionStartResult(string SessionId, string Model, string Cwd, PermissionMode PermissionMode, string[] Capabilities);

/// <summary><c>params</c> запроса <c>session/sendMessage</c>.</summary>
public sealed record SessionSendMessageParams(string SessionId, string Text);

/// <summary><c>params</c> запроса <c>session/interrupt</c>.</summary>
public sealed record SessionInterruptParams(string SessionId);

/// <summary><c>params</c> запроса <c>session/close</c>.</summary>
public sealed record SessionCloseParams(string SessionId);

/// <summary><c>result</c> запроса <c>session/list</c>.</summary>
public sealed record SessionListResult(SessionInfo[] Sessions);

/// <summary>Строка списка сессий.</summary>
/// <param name="State"><see cref="SessionState.Waiting"/> = есть ожидающий апрув.</param>
/// <param name="LastEventAt">Момент последнего события сессии.</param>
/// <param name="WaitingForApproval">Есть ли ожидающий апрув прямо сейчас.</param>
/// <param name="CreatedAt">Момент старта сессии.</param>
public sealed record SessionInfo(
    string SessionId,
    string Harness,
    string AccountId,
    string ProjectPath,
    string? Model,
    SessionState State,
    int? Pid,
    DateTime? LastEventAt,
    bool WaitingForApproval,
    DateTime CreatedAt);

/// <summary>Пустой объект <c>{}</c> — <c>params</c> и <c>result</c> методов, которым нечего передавать (<c>session/list</c>, <c>sendMessage</c>, <c>interrupt</c>, <c>close</c>, <c>approval/respond</c>).</summary>
public sealed record EmptyResult;
