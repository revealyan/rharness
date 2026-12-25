using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using HarnessAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Sessions;

/// <summary>Допуск сессии: аккаунт (detect сейчас, статус invalid — отказ), резерв слота под лимитом, выдача id.</summary>
public sealed partial class SessionManager
{
    /// <summary>
    /// База харнеса (features 4.6): <c>accountId</c> и <c>model</c>, не заданные в спеке, берутся из HarnessDefaults;
    /// нет и базы — accountId обязателен (-32602), модель — дефолт харнеса.
    /// </summary>
    private SessionStartParams WithDefaults(SessionStartParams parms, out string accountId)
    {
        accountId = SessionErrors.Require(parms.AccountId, "accountId");
        return parms;
    }

    private async Task<HarnessAccount> FindAccountAsync(HarnessDefinition harness, string accountId, CancellationToken ct)
    {
        if (!string.Equals(accounts.Harness, harness.Name, StringComparison.OrdinalIgnoreCase))
        {
            throw SessionErrors.NotSupported("harness:" + harness.Name);
        }

        var account = (await accounts.DetectAsync(ct)).FirstOrDefault(a => a.Id == accountId)
            ?? throw SessionErrors.AccountNotFound(accountId);
        if (account.Status == Rharness.Supervisor.Accounts.AccountStatus.Invalid)
        {
            throw SessionErrors.AccountInvalid(accountId, Rharness.Protocol.AccountStatus.Invalid, account.Detail);
        }

        return account;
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
