using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// <c>supervisor/*</c> (R0.8c, страница «О супервизоре»): статус — режим (child · stdio), pid, версия, аптайм, пути данных,
/// живые сессии; <c>shutdown</c> — корректный выход по каналу (сессии закрываются, ответ уходит до выхода, затем <see cref="SupervisorClient.Closed"/>
/// с кодом 0 — та же точка, что и EOF stdin); <c>restart</c> — в child-режиме перезапускает оболочка, супервизор честно
/// отвечает <c>restartSupported: false</c>; <c>logs/tail</c> — последние строки stderr супервизора из кольцевого буфера.
/// </summary>
public sealed class SupervisorApi(RpcConnection connection)
{
    /// <summary>Статус прямо сейчас. Ошибок нет.</summary>
    public Task<SupervisorStatusResult> StatusAsync(CancellationToken ct = default) =>
        connection.CallAsync<SupervisorStatusResult>(Methods.SupervisorStatus, ct);

    /// <summary>Закрыть все сессии (до <paramref name="graceMs"/>, по умолчанию 5000) и выйти с кодом 0. Ответ приходит до выхода.</summary>
    public Task<SupervisorShutdownResult> ShutdownAsync(int? graceMs = null, CancellationToken ct = default) =>
        connection.CallAsync<SupervisorShutdownResult>(Methods.SupervisorShutdown, new SupervisorShutdownParams(graceMs).ToJson(), ct);

    /// <summary>Сможет ли супервизор перезапустить сам себя; в child-режиме — нет (<see cref="SupervisorRestartResult.Reason"/> для подписи).</summary>
    public Task<SupervisorRestartResult> RestartAsync(CancellationToken ct = default) =>
        connection.CallAsync<SupervisorRestartResult>(Methods.SupervisorRestart, ct);

    /// <summary>Последние <paramref name="lines"/> строк лога (по умолчанию 200, потолок 2000). Ошибки: INVALID_PARAMS (lines вне 1–2000).</summary>
    public Task<SupervisorLogsTailResult> LogsTailAsync(int? lines = null, CancellationToken ct = default) =>
        connection.CallAsync<SupervisorLogsTailResult>(Methods.SupervisorLogsTail, new SupervisorLogsTailParams(lines).ToJson(), ct);
}

/// <summary>
/// <c>storage/*</c> (R0.8c, вкладка «Архив и хранение»): статистика базы транскриптов, чистка закрытых старше N дней,
/// экспорт сессии в JSONL, вакуум, очистка всего, кроме живых. Живые сессии не трогает ни один метод.
/// </summary>
public sealed class StorageApi(RpcConnection connection)
{
    /// <summary>Размер базы (+WAL), счётчики сессий по состояниям, события, самое старое событие.</summary>
    public Task<StorageStatsResult> StatsAsync(CancellationToken ct = default) =>
        connection.CallAsync<StorageStatsResult>(Methods.StorageStats, ct);

    /// <summary>Удалить закрытые/умершие сессии старше <paramref name="olderThanDays"/> (1–3650) с их событиями; <paramref name="dryRun"/> — только посчитать.
    /// Ошибки: INVALID_PARAMS (olderThanDays).</summary>
    public Task<StoragePruneResult> PruneAsync(int olderThanDays, bool dryRun = false, CancellationToken ct = default) =>
        connection.CallAsync<StoragePruneResult>(Methods.StoragePrune, new StoragePruneParams(olderThanDays, dryRun).ToJson(), ct);

    /// <summary>Файл <c>exports\&lt;id&gt;-&lt;дата&gt;.jsonl</c> в каталоге данных: строка сессии + события по seq конвертами канала.
    /// Ошибки: SESSION_NOT_FOUND, INVALID_PARAMS (sessionId).</summary>
    public Task<StorageExportResult> ExportAsync(string sessionId, CancellationToken ct = default) =>
        connection.CallAsync<StorageExportResult>(Methods.StorageExport, new StorageExportParams(sessionId).ToJson(), ct);

    /// <summary>Перестроить файл базы после удалений (размер — потом в <see cref="StatsAsync"/>).</summary>
    public Task<EmptyResult> VacuumAsync(CancellationToken ct = default) =>
        connection.CallAsync<EmptyResult>(Methods.StorageVacuum, ct);

    /// <summary>Удалить всё, кроме живых сессий; <paramref name="confirm"/> обязан быть true — иначе INVALID_PARAMS (confirm).</summary>
    public Task<StorageClearResult> ClearAsync(bool confirm = false, CancellationToken ct = default) =>
        connection.CallAsync<StorageClearResult>(Methods.StorageClear, new StorageClearParams(confirm).ToJson(), ct);
}
