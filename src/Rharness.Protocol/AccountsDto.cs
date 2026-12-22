namespace Rharness.Protocol;

/// <summary>Вид аккаунта: OAuth-логин из родного конфига или ключ из env.</summary>
public enum AccountKind { OAuth, ApiKey }

/// <summary>Откуда супервизор узнал аккаунт.</summary>
public enum AccountSource { Config, Env }

/// <summary>Статус аккаунта после проверки.</summary>
public enum AccountStatus { Unknown, Valid, Invalid }

/// <summary>Исход родного логина в уведомлении <c>accounts/loginFinished</c>.</summary>
public enum LoginOutcome { LoggedIn, Cancelled, Failed }

/// <summary><c>params</c> запроса <c>accounts/detect</c>.</summary>
public sealed record AccountsDetectParams(string Harness);

/// <summary><c>params</c> запроса <c>accounts/list</c> — пустой объект.</summary>
public sealed record AccountsListParams;

/// <summary><c>params</c> запроса <c>accounts/validate</c>.</summary>
public sealed record AccountsValidateParams(string AccountId);

/// <summary><c>result</c> запроса <c>accounts/validate</c> — микрозапрос; обновляет кэш статусов.</summary>
public sealed record AccountsValidateResult(AccountStatus Status, string? Detail, DateTime CheckedAt);

/// <summary><c>params</c> запроса <c>accounts/login</c>.</summary>
public sealed record AccountsLoginParams(string Harness);

/// <summary><c>result</c> запроса <c>accounts/login</c> — приходит сразу; окончание — уведомлением.</summary>
public sealed record AccountsLoginResult(string LoginId);

/// <summary><c>result</c> запросов <c>accounts/detect</c> и <c>accounts/list</c>.</summary>
public sealed record AccountsResult(AccountInfo[] Accounts);

/// <summary>Аккаунт. Секреты канал не пересекает никогда.</summary>
/// <param name="Kind"><see cref="AccountKind"/>: сборка 1 — <c>oauth</c> из ~/.claude, <c>apiKey</c> из ANTHROPIC_API_KEY.</param>
/// <param name="Source"><see cref="AccountSource"/>: родной конфиг или env.</param>
/// <param name="Status"><see cref="AccountStatus"/>.</param>
/// <param name="Detail">Пояснение статуса, если есть.</param>
public sealed record AccountInfo(
    string Id,
    string Harness,
    string Name,
    AccountKind Kind,
    AccountSource Source,
    AccountStatus Status,
    string? Detail = null);

/// <summary>Уведомление <c>accounts/loginFinished</c>.</summary>
/// <param name="Outcome"><see cref="LoginOutcome"/>.</param>
/// <param name="AccountId">Появился при <c>loggedIn</c>.</param>
/// <param name="Detail">Текст ошибки при <c>failed</c>.</param>
public sealed record LoginFinishedNotification(
    string LoginId,
    string Harness,
    LoginOutcome Outcome,
    string? AccountId = null,
    string? Detail = null);
