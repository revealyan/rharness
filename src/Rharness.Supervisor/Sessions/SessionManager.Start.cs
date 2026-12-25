using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using AccountStatus = Rharness.Protocol.AccountStatus;
using HarnessAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Старт сессии (docs/protocol.md, раздел 3): проверки спеки → спека запуска → адаптер → init с таймаутом →
/// публикация. Отвечаем после init: модель, права и capabilities известны сразу. Провал до init — процесс убит,
/// сессия в списке не появляется, оболочка получает ошибку раздела 6.
/// </summary>
public sealed partial class SessionManager
{
    public async Task<SessionStartResult> StartAsync(SessionStartParams parms, CancellationToken ct)
    {
        SessionErrors.Require(parms.Harness, "harness");
        SessionErrors.Require(parms.ProjectPath, "projectPath");
        SessionErrors.Require(parms.AccountId, "accountId");
        if (parms.Branch is not null)
        {
            throw SessionErrors.NotSupported("branch");
        }

        if (parms.Worktree is not null)
        {
            throw SessionErrors.NotSupported("worktree");
        }

        // порядок проверок — как в таблице ошибок раздела 3: харнес, аккаунт, проект, установка
        var harness = catalog.Find(parms.Harness) ?? throw SessionErrors.HarnessUnknown(parms.Harness);
        var account = await FindAccountAsync(harness, parms.AccountId, ct);
        if (!fileSystem.DirectoryExists(parms.ProjectPath))
        {
            throw SessionErrors.ProjectNotFound(parms.ProjectPath);
        }

        var launch = locateLaunch(harness) ?? throw SessionErrors.HarnessNotInstalled(harness.Name);
        Reserve();
        try
        {
            return await LaunchAsync(harness, launch, account, parms, ct);
        }
        finally
        {
            Release();
        }
    }

    private async Task<SessionStartResult> LaunchAsync(
        HarnessDefinition harness,
        HarnessLaunch launch,
        HarnessAccount account,
        SessionStartParams parms,
        CancellationToken ct)
    {
        var sessionId = NewSessionId();
        IReadOnlyDictionary<string, string?> accountEnvironment;
        try
        {
            accountEnvironment = accounts.Materialize(account);
        }
        catch (AccountMaterializationException)
        {
            // источник секрета исчез между detect и запуском — аккаунта больше нет
            throw SessionErrors.AccountNotFound(parms.AccountId);
        }

        var spec = specBuilder.Build(sessionId, parms, launch, accountEnvironment);
        var adapter = adapterFactory();
        HarnessRun run;
        try
        {
            run = await adapter.StartAsync(spec, CancellationToken.None);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // exe не нашёлся и т.п. (IProcessLauncher не ловит) — кода выхода нет, в data текст исключения
            await adapter.DisposeAsync();
            throw SessionErrors.HarnessStartFailed(null, null, e.Message);
        }

        var session = new ManagedSession(sessionId, parms, adapter, run, DateTime.UtcNow);
        session.Pump = Task.Run(() => SessionPump.RunAsync(session, Broker, outbound));
        try
        {
            var init = await run.Init.WaitAsync(Options.InitTimeout, ct);
            session.Initialized(init);
            lock (_gate)
            {
                _sessions[sessionId] = session;
            }

            session.Published.TrySetResult();
            return new SessionStartResult(sessionId, init.Model, init.Cwd, init.PermissionMode, adapter.Capabilities.Names());
        }
        catch (TimeoutException)
        {
            var tail = await AbandonAsync(session);
            throw SessionErrors.HandshakeTimeout(Options.InitTimeout, tail);
        }
        catch (HarnessStartException e)
        {
            await AbandonAsync(session);
            throw SessionErrors.HarnessStartFailed(e.ExitCode, e.StderrTail);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await AbandonAsync(session);
            throw;
        }
    }

    /// <summary>Провал старта: насос переходит в режим «только состояние», процесс убит, хвост stderr — в ошибку.</summary>
    private static async Task<string?> AbandonAsync(ManagedSession session)
    {
        session.Published.TrySetCanceled();
        try
        {
            await session.DisposeAsync();
            if (session.Pump is { } pump)
            {
                await pump;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // убить не вышло или насос упал — ошибка старта важнее
        }

        return session.DeathDetails().StderrTail;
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
            throw SessionErrors.AccountInvalid(accountId, AccountStatus.Invalid, account.Detail);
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
