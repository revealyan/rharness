using System.Text.Json.Serialization;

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
/// <param name="ResumeSessionId">R0.5: продолжить нашу сессию с этим id (закрытую или умершую) — харнес получает
/// <c>--resume &lt;harness_session_id&gt;</c>; новая сессия получает новый id и <c>parentId</c> = этому. С ним <c>prompt</c> обязателен
/// (Claude Code не присылает init без хода — проверено на 2.1.229) и харнес должен уметь resume (иначе -32014).</param>
/// <param name="Attachments">R0.4: вложения к первому сообщению — тот же композер, что и для <c>sendMessage</c>; уходят харнесу
/// content-блоками рядом с <c>prompt</c>. Без промпта — тоже ход (картинка без текста — проверено живьём).</param>
public sealed record SessionStartParams(
    string Harness,
    string ProjectPath,
    string? AccountId,
    string? Model = null,
    PermissionMode? PermissionMode = null,
    string? Prompt = null,
    string? Branch = null,
    string? Worktree = null,
    string? ResumeSessionId = null,
    Attachment[]? Attachments = null);

/// <summary><c>result</c> запроса <c>session/start</c> — отвечается после init-сообщения харнеса, поэтому модель и права известны.</summary>
/// <param name="Commands">Id команд меню сессии (R0.6, тот же список, что <c>session/commands</c>); null — старый супервизор.</param>
public sealed record SessionStartResult(
    string SessionId,
    string Model,
    string Cwd,
    PermissionMode PermissionMode,
    string[] Capabilities,
    string[]? Commands = null);

/// <summary><c>params</c> запроса <c>session/sendMessage</c>.</summary>
/// <param name="Text">Текст реплики; пустым может быть только с вложениями (картинка без подписи).</param>
/// <param name="Attachments">R0.4: вложения — файлы и картинки (features 1.17); null — только текст.</param>
public sealed record SessionSendMessageParams(string SessionId, string Text, Attachment[]? Attachments = null);

/// <summary><c>params</c> запроса <c>session/interrupt</c>.</summary>
public sealed record SessionInterruptParams(string SessionId);

/// <summary><c>params</c> запроса <c>session/close</c>.</summary>
public sealed record SessionCloseParams(string SessionId);

/// <summary><c>result</c> запроса <c>session/list</c>.</summary>
public sealed record SessionListResult(SessionInfo[] Sessions);

/// <summary>Строка списка сессий. С R0.5 список включает закрытые и умершие сессии из нашего хранилища (они переживают
/// перезапуск супервизора): у них <see cref="State"/> = <c>exited</c>, <see cref="Pid"/> пуст, есть <see cref="EndReason"/>.</summary>
/// <param name="State"><see cref="SessionState.Waiting"/> = есть ожидающий апрув; <see cref="SessionState.Exited"/> — закрыта или умерла.</param>
/// <param name="LastEventAt">Момент последнего события сессии.</param>
/// <param name="WaitingForApproval">Есть ли ожидающий апрув прямо сейчас.</param>
/// <param name="CreatedAt">Момент старта сессии.</param>
/// <param name="Title">Имя: первая строка промпта, унаследованное при resume или ручное (<c>session/rename</c>); null — имени нет.</param>
/// <param name="ParentId">Чья это продолжение (наш id сессии, которую продолжили через <c>resumeSessionId</c>).</param>
/// <param name="EndReason">Чем кончилась: <c>closed</c> (закрыли) · <c>processExited</c> (процесс умер) · <c>error</c>; null — жива.</param>
/// <param name="Archived">R0.3: строка в архиве — скрыта, пока список не запросили с <c>includeArchived</c>; у живой всегда false.</param>
/// <param name="ProjectId">R0.3: проект сайдбара, к которому привязана (по <c>projectPath</c> при старте); null — «прочая папка».</param>
/// <param name="Source">Откуда строка: <c>live</c> — запущена у нас, <c>imported</c> — импортирована из родного хранилища харнеса
/// (R0.3b, <c>foreign/import</c>: состояние <c>exited</c> без <c>endReason</c>, продолжается как обычная). Необязательное: ответ
/// старого супервизора читается.</param>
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
    DateTime CreatedAt,
    string? Title = null,
    string? ParentId = null,
    SessionEndReason? EndReason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Archived = false,
    string? ProjectId = null,
    SessionSource? Source = null);

/// <summary>Откуда сессия в нашей базе: запущена у нас (<see cref="Live"/>) или импортирована из родного хранилища харнеса (<see cref="Imported"/>).</summary>
public enum SessionSource { Live, Imported }

/// <summary>Пустой объект <c>{}</c> — <c>params</c> и <c>result</c> методов, которым нечего передавать (<c>sendMessage</c>, <c>interrupt</c>, <c>close</c>, <c>approval/respond</c>, <c>project/*</c>).</summary>
public sealed record EmptyResult;
