namespace Rharness.Protocol;

/// <summary>
/// R0.8a — именованные аккаунты по ключу (features 4.1–4.6, 4.9–4.13): <c>accounts/create | update | delete | models</c>
/// и «база» харнеса <c>defaults/get | set</c>. Секрет идёт по каналу только в запросах create / update
/// (оболочка → супервизор) и никогда — в ответах.
/// </summary>

/// <summary><c>params</c> запроса <c>accounts/create</c>.</summary>
/// <param name="Name">Имя для человека; пустое — -32602.</param>
/// <param name="Harness">Харнес из каталога (пока <c>claude</c>).</param>
/// <param name="Kind"><c>apiKey</c> — нужны <paramref name="Provider"/> и <paramref name="ApiKey"/>; <c>native</c> — родной конфиг под именем, оба игнорируются.</param>
/// <param name="Provider">Для <c>apiKey</c>: <see cref="AccountProvider"/>.</param>
/// <param name="ApiKey">Секрет; для <c>native</c> не нужен. В ответах не возвращается.</param>
/// <param name="BaseUrl">Свой base URL; null — стандартный для провайдера.</param>
public sealed record AccountsCreateParams(
    string Name,
    string Harness,
    AccountKind Kind,
    AccountProvider? Provider = null,
    string? ApiKey = null,
    string? BaseUrl = null);

/// <summary>
/// <c>params</c> запроса <c>accounts/update</c>: null — не менять. <paramref name="BaseUrl"/> пустой строкой —
/// сбросить на стандартный для провайдера. <paramref name="ApiKey"/> — заменить ключ (убрать ключ нельзя, только удалить аккаунт).
/// </summary>
public sealed record AccountsUpdateParams(string AccountId, string? Name = null, string? BaseUrl = null, string? ApiKey = null);

/// <summary><c>params</c> запроса <c>accounts/delete</c>: удаляет метаданные и секрет; база харнеса, указывавшая на аккаунт, сбрасывается.</summary>
public sealed record AccountsDeleteParams(string AccountId);

/// <summary><c>params</c> запроса <c>accounts/models</c>: <paramref name="Refresh"/> — мимо кэша (10 минут).</summary>
public sealed record AccountsModelsParams(string AccountId, bool Refresh = false);

/// <summary>Модель провайдера: <c>id</c> — как его понимает API (уходит в <c>session/start.model</c>); <c>displayName</c> — если провайдер дал.</summary>
public sealed record ModelInfo(string Id, string? DisplayName = null);

/// <summary><c>result</c> запроса <c>accounts/models</c>: список отсортирован по id; <paramref name="FetchedAt"/> — момент запроса к провайдеру (UTC).</summary>
public sealed record AccountsModelsResult(string AccountId, ModelInfo[] Models, DateTime FetchedAt, bool FromCache);

/// <summary><c>result</c> запросов <c>accounts/create</c> и <c>accounts/update</c>.</summary>
public sealed record AccountResult(AccountInfo Account);

/// <summary><c>params</c> запроса <c>defaults/get</c> — «база» харнеса (features 4.6).</summary>
public sealed record DefaultsGetParams(string Harness);

/// <summary>«База» харнеса: аккаунт и модель, которые <c>session/start</c> берёт, когда поля не заданы; null — не задано.</summary>
public sealed record HarnessDefault(string Harness, string? AccountId, string? Model);

/// <summary>
/// <c>params</c> запроса <c>defaults/set</c>: null — сбросить поле; оба null — убрать запись. <paramref name="AccountId"/>
/// должен существовать (<c>accounts/list</c>), иначе -32007.
/// </summary>
public sealed record DefaultsSetParams(string Harness, string? AccountId, string? Model);
