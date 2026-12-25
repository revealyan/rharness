using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>Методы <c>harnesses/*</c> (раздел 3): каталог с закреплённой версией, статус установки, установка с прогрессом.</summary>
public sealed class HarnessesApi(RpcConnection connection)
{
    /// <summary>Статичный каталог; в сборке 1 только <c>claude</c>.</summary>
    public Task<HarnessesCatalogResult> CatalogAsync(CancellationToken ct = default) =>
        connection.CallAsync<HarnessesCatalogResult>(Methods.HarnessesCatalog, ct);

    /// <summary>Состояние каждого харнеса каталога: notInstalled / installed / installedOutdated, путь, capabilities.</summary>
    public Task<HarnessesStatusResult> StatusAsync(CancellationToken ct = default) =>
        connection.CallAsync<HarnessesStatusResult>(Methods.HarnessesStatus, ct);

    /// <summary>
    /// Долгий запрос (<see cref="RpcTimeouts.Long"/>): результат — по окончании установки, прогресс — уведомлениями
    /// <c>harnesses/installProgress</c>, которые этому харнесу, попадают в <paramref name="progress"/>.
    /// Ошибки: HARNESS_UNKNOWN, SUPERVISOR_BUSY, HARNESS_INSTALL_FAILED.
    /// </summary>
    public async Task<HarnessStatus> InstallAsync(string harness, IProgress<InstallProgressNotification>? progress = null, CancellationToken ct = default)
    {
        Action<InstallProgressNotification>? relay = progress is null ? null : notification =>
        {
            if (notification.Harness == harness)
            {
                progress.Report(notification);
            }
        };

        connection.InstallProgress += relay;
        try
        {
            var result = await connection
                .CallAsync<HarnessesInstallResult>(Methods.HarnessesInstall, new HarnessesInstallParams(harness).ToJson(), ct, RpcTimeouts.Long)
                .ConfigureAwait(false);
            return result.Harness;
        }
        finally
        {
            connection.InstallProgress -= relay;
        }
    }
}
