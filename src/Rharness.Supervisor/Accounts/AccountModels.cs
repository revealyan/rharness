namespace Rharness.Supervisor.Accounts;

/// <summary>Тип учётных данных харнеса: вход через провайдера (OAuth) или ключ / токен.</summary>
public enum AccountKind
{
    OAuth,
    ApiKey,
}

/// <summary>Откуда найден аккаунт: родной конфиг харнеса или переменная окружения.</summary>
public enum AccountSource
{
    Config,
    Env,
}

/// <summary>Состояние аккаунта после detect / validate: неизвестно / рабочий / протух.</summary>
public enum AccountStatus
{
    Unknown,
    Valid,
    Invalid,
}

/// <summary>Чем закончился родной вход.</summary>
public enum LoginOutcome
{
    LoggedIn,
    Cancelled,
    Failed,
}

/// <summary>
/// Найденный аккаунт без секрета: только ссылка на источник (файл родного конфига или имя переменной окружения —
/// в <see cref="Detail"/>) и маска. Секрет читается заново в момент материализации (<see cref="IAccountProvider.Materialize"/>)
/// и по проводам не ходит.
/// </summary>
public sealed record AccountInfo(
    string Id,
    string Harness,
    string Name,
    AccountKind Kind,
    AccountSource Source,
    AccountStatus Status = AccountStatus.Unknown,
    string? Detail = null,
    string? SecretMask = null);

/// <summary>Итог validate: статус, пояснение и время проверки.</summary>
public sealed record AccountValidation(AccountStatus Status, string? Detail, DateTimeOffset CheckedAt);

/// <summary>Итог login: как закончился родной вход и что нашлось после него.</summary>
public sealed record LoginResult(LoginOutcome Outcome, AccountInfo? Account, string? Detail);
