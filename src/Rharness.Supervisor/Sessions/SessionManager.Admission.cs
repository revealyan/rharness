using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using CoreStatus = Rharness.Supervisor.Accounts.AccountStatus;
using CoreKind = Rharness.Supervisor.Accounts.AccountKind;

namespace Rharness.Supervisor.Sessions;

/// <summary>Чем запускаем: id аккаунта, его статус и материализация — native (провайдер харнеса) или именованный (KeyAccounts).</summary>
public sealed record AccountBinding(string Id, CoreStatus Status, string? Detail, Func<IReadOnlyDictionary<string, string?>> Materialize);

/// <summary>Допуск сессии: база харнеса, аккаунт (native — detect сейчас; именованный — магазин; invalid — отказ), резерв слота под лимитом, выдача id.</summary>
public sealed partial class SessionManager
{
    /// <summary>
    /// База харнеса (features 4.6): <c>accountId</c> и <c>model</c>, не заданные в спеке, берутся из
    /// <see cref="KeyAccounts.Defaults"/>; нет и базы — accountId обязателен (-32602), модель — дефолт харнеса.
    /// </summary>
    private SessionStartParams WithDefaults(SessionStartParams parms, HarnessDefinition harness, out string accountId)
    {
        var entry = keyAccounts?.Defaults.Get(harness.Name);
        accountId = (string.IsNullOrWhiteSpace(parms.AccountId) ? null : parms.AccountId) ?? entry?.AccountId ?? throw SessionErrors.Missing("accountId");
        return parms with { AccountId = accountId, Model = parms.Model ?? entry?.Model };
    }

    /// <summary>Именованный аккаунт — из магазина (статус из метаданных), иначе native — как раньше: detect сейчас.</summary>
    private async Task<AccountBinding> ResolveAccountAsync(HarnessDefinition harness, string accountId, CancellationToken ct)
    {
        if (keyAccounts?.Materializer.Find(accountId) is { } stored)
        {
            if (stored.Status == CoreStatus.Invalid)
            {
                throw SessionErrors.AccountInvalid(accountId, Rharness.Protocol.AccountStatus.Invalid, stored.LastError);
            }

            // матрица «харнес × провайдер» (ответ 9): Codex с ключом Anthropic — авторутинг, не сделано → NOT_SUPPORTED codex:anthropic
            if (stored.Kind == CoreKind.ApiKey && stored.Provider is { } provider && !HarnessProviders.IsSupported(harness.Name, provider))
            {
                throw SessionErrors.NotSupported(HarnessProviders.Feature(harness.Name, provider));
            }

            // материализация — по харнесу сессии (один аккаунт кормит несколько харнесов)
            return new AccountBinding(accountId, stored.Status, stored.LastError, () => keyAccounts.Materializer.Materialize(stored, harness.Name));
        }

        if (!string.Equals(accounts.Harness, harness.Name, StringComparison.OrdinalIgnoreCase))
        {
            throw SessionErrors.NotSupported("harness:" + harness.Name);
        }

        var account = (await accounts.DetectAsync(ct)).FirstOrDefault(a => a.Id == accountId)
            ?? throw SessionErrors.AccountNotFound(accountId);
        if (account.Status == CoreStatus.Invalid)
        {
            throw SessionErrors.AccountInvalid(accountId, Rharness.Protocol.AccountStatus.Invalid, account.Detail);
        }

        return new AccountBinding(accountId, account.Status, account.Detail, () => accounts.Materialize(account));
    }

    /// <summary>Лимит параллельных: живые сессии плюс запускающиеся; превышен → <c>SUPERVISOR_BUSY</c>.</summary>
    private void Reserve()
    {
        lock (_gate)
        {
            if (_sessions.Values.Count(s => !s.IsExited) + _starting >= Options.MaxSessions)
            {
                throw SessionErrors.SupervisorBusy("session/start");
            }

            _starting++;
        }
    }

    private void Release()
    {
        lock (_gate)
        {
            _starting--;
        }
    }

    /// <summary>Непрозрачный id вида <c>s_7f3a</c> — как в примерах протокола.</summary>
    private static string NewSessionId() => "s_" + Guid.NewGuid().ToString("N")[..12];
}
