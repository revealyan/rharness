using Rharness.Adapters;
using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Старт сессии (docs/protocol.md, раздел 3): проверки спеки → спека запуска → адаптер → init с таймаутом →
/// публикация (в память и в хранилище). Отвечаем после init: модель, права и capabilities известны сразу.
/// Провал до init — процесс убит, сессия нигде не появляется, оболочка получает ошибку раздела 6.
/// Проверки аккаунта и резерв слота — SessionManager.Admission.cs; продолжение — SessionManager.Resume.cs.
/// </summary>
public sealed partial class SessionManager
{
    public Task<SessionStartResult> StartAsync(SessionStartParams parms, CancellationToken ct) => StartCoreAsync(parms, null, ct);

    /// <param name="adoption">Перенос (R0.5c, <c>session/handoff</c>): новая сессия — дочка <see cref="Adoption.ParentId"/> с готовым именем.</param>
    private async Task<SessionStartResult> StartCoreAsync(SessionStartParams parms, Adoption? adoption, CancellationToken ct)
    {
        SessionErrors.Require(parms.Harness, "harness");
        SessionErrors.Require(parms.ProjectPath, "projectPath");
        if (parms.Branch is not null)
        {
            throw SessionErrors.NotSupported("branch");
        }

        if (parms.Worktree is not null)
        {
            throw SessionErrors.NotSupported("worktree");
        }

        // R0.4: вложения к первому сообщению — те же лимиты, что у sendMessage; с вложениями и без текста — тоже ход
        if (AttachmentLimits.Check(parms.Attachments, out _) is { } reason)
        {
            throw SessionErrors.Attachments(reason, null);
        }

        if (parms.Attachments is { Length: > 0 })
        {
            parms = parms with { Prompt = parms.Prompt ?? string.Empty };
        }

        // порядок проверок — как в таблице ошибок раздела 3: харнес, аккаунт, проект, установка
        var harness = catalog.Find(parms.Harness) ?? throw SessionErrors.HarnessUnknown(parms.Harness);
        parms = WithDefaults(parms, harness, out var accountId);
        var binding = await ResolveAccountAsync(harness, accountId, ct);
        if (!fileSystem.DirectoryExists(parms.ProjectPath))
        {
            throw SessionErrors.ProjectNotFound(parms.ProjectPath);
        }

        var resume = parms.ResumeSessionId is { } resumeId ? ResolveResume(resumeId, parms) : null;
        var launch = locateLaunch(harness) ?? throw SessionErrors.HarnessNotInstalled(harness.Name);
        Reserve();
        try
        {
            return await LaunchAsync(harness, launch, binding, parms, resume, adoption, ct);
        }
        finally
        {
            Release();
        }
    }

    private async Task<SessionStartResult> LaunchAsync(
        HarnessDefinition harness,
        HarnessLaunch launch,
        AccountBinding binding,
        SessionStartParams parms,
        Resume? resume,
        Adoption? adoption,
        CancellationToken ct)
    {
        var sessionId = NewSessionId();
        IReadOnlyDictionary<string, string?> accountEnvironment;
        try
        {
            accountEnvironment = binding.Materialize();
        }
        catch (AccountMaterializationException)
        {
            // источник секрета исчез между detect и запуском — аккаунта больше нет
            throw SessionErrors.AccountNotFound(binding.Id);
        }

        var adapter = adapterFactory(harness); // по харнесу: Claude и Codex — свои адаптеры (АДР-001)
        if (resume is not null && !adapter.Capabilities.Resume)
        {
            await adapter.DisposeAsync();
            throw SessionErrors.NotSupported("resume");
        }

        try
        {
            adapter.CheckAttachments(parms.Attachments); // R0.4: харнес не примет — -32602 до запуска процесса
        }
        catch (HarnessAttachmentException e)
        {
            await adapter.DisposeAsync();
            throw SessionErrors.Attachments(e.Reason, e.Name);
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
        // перенесённой (R0.5c) — «→ старое имя», её задаст Adopt; проект сайдбара — по пути (R0.3): папка, добавленная
        // в список, становится группой с именем; задачи стикера продолженной — тоже от родителя (R0.6): у харнеса при --resume те же id задач
        var title = adoption is null ? resume?.Title ?? SessionTitles.FromPrompt(parms.Prompt) : null;
        var session = new ManagedSession(sessionId, parms, adapter, run, DateTime.UtcNow, title, Projects.FindProjectByPath(parms.ProjectPath)?.Id, resume?.TitleManual ?? false);
        if (adoption is not null)
        {
            session.Adopt(adoption.ParentId, adoption.Title);
        }

        if (parms.ResumeSessionId is { } parentId)
        {
            session.Tasks.Inherit(store.LoadTasks(parentId));
        }

        session.Pump = Task.Run(() => SessionPump.RunAsync(session, Broker, outbound, store, titler is null ? null : TitleDueAsync));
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
            session.PersistTasks(store); // унаследованные при resume задачи — строке сессии уже куда ссылаться
            session.Published.TrySetResult();
            return new SessionStartResult(sessionId, init.Model, init.Cwd, init.PermissionMode, adapter.Capabilities.Names(), SessionCommands.Ids(adapter.Capabilities));
        }
        catch (TimeoutException)
        {
            var tail = await AbandonAsync(session);
            throw SessionErrors.HandshakeTimeout(Options.InitTimeout, tail);
        }
        catch (HarnessStartException e)
        {
            await AbandonAsync(session);
            // хвост stderr — когда процесс умер; текст исключения — когда харнес ответил ошибкой на рукопожатие
            // (Codex: «Codex не создал нить: …» — иначе причина не доходила до оболочки; найдено живьём в R0.11a)
            throw SessionErrors.HarnessStartFailed(e.ExitCode, e.StderrTail ?? e.Message);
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
