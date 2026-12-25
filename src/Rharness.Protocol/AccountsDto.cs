namespace Rharness.Protocol;

/// <summary>
/// Вид аккаунта: <see cref="Native"/> — родной конфиг харнеса (OAuth в ~/.claude или ключ в env — подтип в
/// <see cref="AccountSource"/>); <see cref="ApiKey"/> — именованный аккаунт с нашим ключом провайдера
/// (<see cref="AccountProvider"/>, R0.8a). ? решение дочки: для native подтип (OAuth / ключ) различает source.
/// </summary>
public enum AccountKind { Native, ApiKey }

/// <summary>Откуда супервизор узнал native-аккаунт: config — родной конфиг (OAuth), env — переменная окружения (ключ).</summary>
public enum AccountSource { Config, Env }

/// <summary>Статус аккаунта после проверки. <see cref="Error"/> — проверить не удалось (сеть, HTTP 5xx): ключ не виноват.</summary>
public enum AccountStatus { Unknown, Valid, Invalid, Error }

/// <summary>Провайдер ключа аккаунта (ответ владельца 9): на старте Anthropic, Z.ai, OpenAI.</summary>
/// <remarks>? решение дочки: член <c>Openai</c> — политика имён enum даёт на проводе <c>"openai"</c>; <c>OpenAi</c> дал бы <c>"openAi"</c>.</remarks>
public enum AccountProvider { Anthropic, Zai, Openai }

/// <summary>Исход родного логина в уведомлении <c>accounts/loginFinished</c>.</summary>
public enum LoginOutcome { LoggedIn, Cancelled, Failed }

/// <summary><c>params</c> запроса <c>accounts/detect</c>.</summary>
public sealed record AccountsDetectParams(string Harness);

/// <summary><c>params</c> запроса <c>accounts/list</c> — пустой объект.</summary>
public sealed record AccountsListParams;

/// <summary><c>params</c> запроса <c>accounts/validate</c> — native (микрозапрос установленным харнесом или env-ключом) и apiKey (HTTP к провайдеру).</summary>
public sealed record AccountsValidateParams(string AccountId);

/// <summary><c>result</c> запроса <c>accounts/validate</c> — микрозапрос; обновляет кэш статусов / метаданные аккаунта.</summary>
public sealed record AccountsValidateResult(AccountStatus Status, string? Detail, DateTime CheckedAt);

/// <summary><c>params</c> запроса <c>accounts/login</c>.</summary>
public sealed record AccountsLoginParams(string Harness);

/// <summary><c>result</c> запроса <c>accounts/login</c> — приходит сразу; окончание — уведомлением.</summary>
public sealed record AccountsLoginResult(string LoginId);

/// <summary><c>result</c> запросов <c>accounts/detect</c> и <c>accounts/list</c>: native (что нашёл detect) и apiKey (метаданные из accounts.json).</summary>
public sealed record AccountsResult(AccountInfo[] Accounts);

/// <summary>Аккаунт. Секреты канал не пересекает никогда — только <see cref="HasKey"/>.</summary>
/// <param name="Kind"><see cref="AccountKind"/>: <c>native</c> — родной конфиг, <c>apiKey</c> — наш именованный аккаунт.</param>
/// <param name="Status"><see cref="AccountStatus"/>.</param>
/// <param name="Detail">Пояснение статуса человекочитаемо (источник · маска · итог проверки); null — нет.</param>
/// <param name="Source">Только для <c>native</c>: <see cref="AccountSource"/>.</param>
/// <param name="Provider">Только для <c>apiKey</c>: <see cref="AccountProvider"/>.</param>
/// <param name="BaseUrl">Только для <c>apiKey</c>: переопределённый base URL; null — стандартный для провайдера.</param>
/// <param name="HasKey">Только для <c>apiKey</c>: секрет на месте (не читая его).</param>
/// <param name="CreatedAt">Только для <c>apiKey</c>: когда создан, UTC.</param>
/// <param name="LastValidatedAt">Когда последний раз проверяли (<c>accounts/validate</c>), UTC.</param>
/// <param name="LastError">Текст последней неудачной проверки (<c>invalid</c> / <c>error</c>).</param>
public sealed record AccountInfo(
    string Id,
    string Harness,
    string Name,
    AccountKind Kind,
    AccountStatus Status,
    string? Detail = null,
    AccountSource? Source = null,
    AccountProvider? Provider = null,
    string? BaseUrl = null,
    bool? HasKey = null,
    DateTime? CreatedAt = null,
    DateTime? LastValidatedAt = null,
    string? LastError = null);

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
