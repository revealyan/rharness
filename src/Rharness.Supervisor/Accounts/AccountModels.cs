namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Вид аккаунта: <see cref="Native"/> — родной конфиг харнеса, как в консоли (подтип — <see cref="AccountSource"/>:
/// OAuth в ~/.claude или ключ в env); <see cref="ApiKey"/> — именованный аккаунт с нашим ключом провайдера
/// (<see cref="AccountRecord"/>, R0.8a). Значения совпадают с Rharness.Protocol.AccountKind по порядку.
/// </summary>
public enum AccountKind
{
    Native,
    ApiKey,
}

/// <summary>Откуда найден native-аккаунт: родной конфиг харнеса (OAuth) или переменная окружения (ключ).</summary>
public enum AccountSource
{
    Config,
    Env,
}

/// <summary>Состояние аккаунта после detect / validate: неизвестно / рабочий / протух / проверить не удалось (сеть, 5xx).</summary>
public enum AccountStatus
{
    Unknown,
    Valid,
    Invalid,
    Error,
}

/// <summary>Провайдер ключа именованного аккаунта (ответ владельца 9). Значения совпадают с Rharness.Protocol.AccountProvider по порядку.</summary>
public enum AccountProvider
{
    Anthropic,
    Zai,
    Openai,
}

/// <summary>Чем закончился родной вход.</summary>
public enum LoginOutcome
{
    LoggedIn,
    Cancelled,
    Failed,
}

/// <summary>
/// Найденный native-аккаунт без секрета: только ссылка на источник (файл родного конфига или имя переменной окружения —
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

/// <summary>
/// Метаданные именованного аккаунта (accounts.json, блок AccountStore) — без секрета: ключ лежит в
/// <see cref="ISecretStore"/> под <see cref="Id"/>. Для <see cref="AccountKind.ApiKey"/> заданы <see cref="Provider"/>
/// и, возможно, <see cref="BaseUrl"/>; <see cref="AccountKind.Native"/> — родной конфиг харнеса под именем.
/// </summary>
/// <param name="CreatedAt">Когда создан, UTC.</param>
/// <param name="BaseUrl">Свой base URL; null — стандартный для провайдера (<see cref="ProviderEndpoints"/>).</param>
/// <param name="LastError">Текст последней неудачной проверки (статус invalid / error).</param>
public sealed record AccountRecord(
    string Id,
    string Name,
    string Harness,
    AccountKind Kind,
    DateTime CreatedAt,
    AccountProvider? Provider = null,
    string? BaseUrl = null,
    AccountStatus Status = AccountStatus.Unknown,
    DateTime? LastValidatedAt = null,
    string? LastError = null);
