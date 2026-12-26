namespace Rharness.Protocol;

/// <summary>
/// R0.8c — лимиты плана (features 1.24, ответ владельца 11: недельные и 5-часовые — реализация любая).
/// Три источника (docs/references-2/limits.md): REST подписки Claude по OAuth-токену родного конфига, квота Z.ai по ключу
/// аккаунта; для ключа Anthropic API источника нет. Секреты канал не пересекают.
/// </summary>

/// <summary>Откуда взяты окна: <see cref="Oauth"/> — <c>api.anthropic.com/api/oauth/usage</c>; <see cref="Zai"/> — <c>/api/monitor/usage/quota/limit</c>; <see cref="None"/> — источника нет (ключ Anthropic API, нечего спросить).</summary>
public enum UsageSource { Oauth, Zai, None }

/// <summary>Одно окно лимита.</summary>
/// <param name="UsedPct">Израсходовано, 0–100 — наша цифра (Z.ai: <c>100·currentValue/usage</c>; OAuth: их <c>utilization</c>).</param>
/// <param name="ResetsAt">Когда окно сбросится, UTC; null — провайдер не сказал.</param>
/// <param name="Utilization">Их собственная цифра, когда отличается от нашей (Z.ai <c>percentage</c> — округлена вниз); null — совпадает или нет.</param>
public sealed record UsageWindow(double UsedPct, DateTime? ResetsAt = null, double? Utilization = null);

/// <summary><c>params</c> запроса <c>accounts/usage</c>.</summary>
/// <param name="AccountId">Из <c>accounts/list</c> — именованный или native.</param>
/// <param name="Refresh">Мимо кэша (5 минут).</param>
public sealed record AccountsUsageParams(string AccountId, bool Refresh = false);

/// <summary><c>result</c> запроса <c>accounts/usage</c> и поле <c>usage</c> уведомления <c>accounts/usageChanged</c>.</summary>
/// <param name="FiveHour">Окно «5 часов»; null — провайдер его не дал или источника нет.</param>
/// <param name="Weekly">Окно «неделя»; null — то же.</param>
/// <param name="Source"><see cref="UsageSource"/>.</param>
/// <param name="FetchedAt">Когда спросили провайдера (UTC); null — не спрашивали.</param>
/// <param name="Error">Почему лимитов нет (сеть, 401, нет токена) — человекочитаемо, без секретов; null — всё хорошо.</param>
public sealed record AccountsUsageResult(
    string AccountId,
    UsageWindow? FiveHour = null,
    UsageWindow? Weekly = null,
    UsageSource Source = UsageSource.None,
    DateTime? FetchedAt = null,
    string? Error = null);

/// <summary>Уведомление <c>accounts/usageChanged</c>: фоновый опрос (10 минут), пока у аккаунта есть живая сессия.</summary>
public sealed record AccountsUsageChangedNotification(string AccountId, AccountsUsageResult Usage);
