using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using HarnessAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Старт сессии (docs/protocol.md, раздел 3): проверки спеки → спека запуска → адаптер → init с таймаутом →
/// публикация (в память и в хранилище). Отвечаем после init: модель, права и capabilities известны сразу.
/// Провал до init — процесс убит, сессия нигде не появляется, оболочка получает ошибку раздела 6.
/// Проверки аккаунта и резерв слота — SessionManager.Admission.cs; продолжение — SessionManager.Resume.cs.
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

        var resume = parms.ResumeSessionId is { } resumeId ? ResolveResume(resumeId, parms) : null;
        var launch = locateLaunch(harness) ?? throw SessionErrors.HarnessNotInstalled(harness.Name);
        Reserve();
        try
        {
            return await LaunchAsync(harness, launch, account, parms, resume, ct);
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
        Resume? resume,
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

        var adapter = adapterFactory();
        if (resume is not null && !adapter.Capabilities.Resume)
        {
            await adapter.DisposeAsync();
            throw SessionErrors.NotSupported("resume");
        }

        var spec = specBuilder.Build(sessionId, parms, launch, accountEnvironment, resume?.HarnessSessionId);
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

        // имя продолженной — от родителя (первый промпт «продолжай» именем не бывает); новой — первый промпт;
        // проект сайдбара — по пути (R0.3): папка, добавленная в список, становится группой с именем
        var title = resume?.Title ?? SessionTitles.FromPrompt(parms.Prompt);
        var session = new ManagedSession(sessionId, parms, adapter, run, DateTime.UtcNow, title, Projects.FindProjectByPath(parms.ProjectPath)?.Id);
        session.Pump = Task.Run(() => SessionPump.RunAsync(session, Broker, outbound, store));
        try
        {
            var init = await run.Init.WaitAsync(Options.InitTimeout, ct);
            session.Initialized(init);
            lock (_gate)
            {
                _sessions[sessionId] = session;
            }

            // строка хранилища — после init: известны модель, права и id сессии харнеса (ключ будущего resume)
            store.Save(session.Record());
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
}
