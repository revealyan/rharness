using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Storage;

namespace Rharness.Supervisor.Sessions;

/// <summary>
/// Чужие сессии харнеса (R0.3b, features 2.5): список из родного хранилища (только чтение), импорт в нашу базу,
/// «забыть». Наша база — источник правды (развилка 4): у нас появляется только импортированное; родной файл не трогается.
/// Импортированная строка: <c>source = imported</c>, <c>state = exited</c>, без <c>endReason</c>, <c>harness_session_id</c>
/// = id харнеса (родной jsonl дописывает сам Claude Code при <c>--resume</c>), <c>project_path</c> = <c>cwd</c> записей,
/// аккаунт пуст («база харнеса» при продолжении). Продолжить её можно как обычную закрытую — <c>resumeSessionId</c>.
/// Работа синхронная (файл читается один раз), ошибка уходит в задачу — как у остальных методов.
/// </summary>
public sealed class ForeignSessions(
    ClaudeNativeSessions native,
    HarnessCatalog catalog,
    IForeignSessionStore foreign)
{
    /// <summary><c>foreign/list</c>: последние сверху; уже импортированные скрыты, если не <c>includeImported</c>.</summary>
    public Task<ForeignListResult> ListAsync(ForeignListParams parms, CancellationToken ct) => Guard(() => List(parms));

    /// <summary><c>foreign/import</c>: файл → события; повторный импорт того же <c>nativeId</c> заменяет прежний.</summary>
    public Task<ForeignImportResult> ImportAsync(ForeignImportParams parms, CancellationToken ct) => Guard(() => Import(parms));

    /// <summary><c>foreign/forget</c>: строка и события удаляются из нашей базы, родной файл остаётся.</summary>
    public Task<EmptyResult> ForgetAsync(ForeignForgetParams parms, CancellationToken ct) => Guard(() =>
    {
        var sessionId = SessionErrors.Require(parms.SessionId, "sessionId");
        return foreign.Forget(sessionId) ? new EmptyResult() : throw SessionErrors.SessionNotFound(sessionId);
    });

    private ForeignListResult List(ForeignListParams parms)
    {
        RequireSupported(parms.Harness);
        var imported = foreign.ImportedHarnessIds(ClaudeNativeSessions.HarnessName);
        var sessions = native.List()
            .Select(info => info with { Imported = imported.Contains(info.NativeId) })
            .Where(info => parms.IncludeImported || !info.Imported)
            .ToArray();
        return new ForeignListResult(sessions, imported.Count);
    }

    private ForeignImportResult Import(ForeignImportParams parms)
    {
        RequireSupported(parms.Harness);
        var nativeId = SessionErrors.Require(parms.NativeId, "nativeId");
        var file = native.FindFile(nativeId) ?? throw NotFound(nativeId);
        var transcript = ClaudeNativeReader.Read(file);
        if (transcript.Records.Count == 0)
        {
            throw NotFound(nativeId); // пустой или целиком битый файл — импортировать нечего
        }

        var info = ClaudeNativeSummary.Build(file, transcript.Records, []);
        var sessionId = NewSessionId();
        var events = ForeignTranscriptMapper.Map(sessionId, info.ProjectPath, transcript.Records);
        var record = new SessionRecord(
            sessionId, ClaudeNativeSessions.HarnessName, string.Empty, info.ProjectPath, SessionState.Exited, info.StartedAt,
            info.Title, info.Model, null, events[^1].At, nativeId, null, null, null, null, null, SessionSource.Imported);
        foreign.Import(record, events);
        return new ForeignImportResult(sessionId, events.Count, transcript.SkippedLines, transcript.Truncated);
    }

    /// <summary>Пока читаем только Claude Code; чужие сессии другого харнеса — NOT_SUPPORTED.</summary>
    private void RequireSupported(string? harness)
    {
        var name = SessionErrors.Require(harness, "harness");
        var definition = catalog.Find(name) ?? throw SessionErrors.HarnessUnknown(name);
        if (definition.Name != ClaudeNativeSessions.HarnessName)
        {
            throw SessionErrors.NotSupported("foreign:" + definition.Name);
        }
    }

    private static RpcException NotFound(string nativeId) => new(HostErrors.InvalidParams("nativeId", "notFound"));

    private static string NewSessionId() => "s_" + Guid.NewGuid().ToString("N")[..12];

    private static Task<T> Guard<T>(Func<T> work)
    {
        try
        {
            return Task.FromResult(work());
        }
        catch (RpcException e)
        {
            return Task.FromException<T>(e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Task.FromException<T>(new RpcException(HostErrors.InternalError(e.Message)));
        }
    }
}
