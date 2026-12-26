using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// <c>foreign/*</c> (R0.3b, features 2.5): чужие сессии харнеса в его родном хранилище — список, импорт в нашу базу,
/// «забыть». После <see cref="ForeignImportAsync"/> сессия появляется в <c>session/list</c> с <c>source: imported</c>;
/// открывать и продолжать её — обычными <c>session/history</c> и <c>resumeSessionId</c>.
/// </summary>
public sealed partial class SessionsApi
{
    /// <summary>Чужие сессии, последние сверху; уже импортированные скрыты, кроме случая <paramref name="includeImported"/> (тогда с <c>imported: true</c>).</summary>
    public Task<ForeignListResult> ForeignListAsync(string harness, bool includeImported = false, CancellationToken ct = default) =>
        connection.CallAsync<ForeignListResult>(Methods.ForeignList, new ForeignListParams(harness, includeImported).ToJson(), ct);

    /// <summary>Импорт: <paramref name="nativeId"/> — из <c>foreign/list</c>; результат — наш <c>sessionId</c> и счётчики (битые строки, усечение).</summary>
    public Task<ForeignImportResult> ForeignImportAsync(string harness, string nativeId, CancellationToken ct = default) =>
        connection.CallAsync<ForeignImportResult>(Methods.ForeignImport, new ForeignImportParams(harness, nativeId).ToJson(), ct);

    /// <summary>Удалить импортированную строку и события из нашей базы (родной файл харнеса не трогается).</summary>
    public Task ForeignForgetAsync(string sessionId, CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.ForeignForget, new ForeignForgetParams(sessionId).ToJson(), ct);
}
