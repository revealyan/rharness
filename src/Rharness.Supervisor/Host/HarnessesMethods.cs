using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Привязка <c>harnesses/*</c> к блоку Harnesses (docs/protocol.md, раздел 3): catalog — наш список с закреплёнными
/// версиями; status — по каждому харнесу каталога через локатор; install — долгий запрос: установщик с прогрессом
/// уведомлениями (<see cref="ChannelProgress"/>), результат — статус как в status. Одна установка за раз →
/// <c>SUPERVISOR_BUSY</c>; <see cref="HarnessInstallException"/> → <c>HARNESS_INSTALL_FAILED</c> с причиной и хвостом вывода.
/// </summary>
public sealed class HarnessesMethods(
    HarnessCatalog catalog,
    HarnessInstaller installer,
    HarnessLocator locator,
    OutboundCalls outbound)
{
    private readonly SemaphoreSlim _installGate = new(1, 1);

    /// <summary>Статичный каталог: имя, заголовок, закреплённая версия (размер загрузки в сборке 1 неизвестен).</summary>
    public Task<HarnessesCatalogResult> CatalogAsync(EmptyResult parms, CancellationToken ct) =>
        Task.FromResult(new HarnessesCatalogResult(catalog.All.Select(h => new CatalogEntry(h.Name, h.Title, h.Version)).ToArray()));

    public Task<HarnessesStatusResult> StatusAsync(EmptyResult parms, CancellationToken ct) =>
        Task.FromResult(new HarnessesStatusResult(catalog.All.Select(StatusOf).ToArray()));

    public async Task<HarnessesInstallResult> InstallAsync(HarnessesInstallParams parms, CancellationToken ct)
    {
        var name = ResourceErrors.Require(parms.Harness, "harness");
        var harness = catalog.Find(name) ?? throw ResourceErrors.HarnessUnknown(name);
        if (!_installGate.Wait(0))
        {
            throw ResourceErrors.SupervisorBusy(Methods.HarnessesInstall);
        }

        try
        {
            await installer.InstallAsync(harness, new ChannelProgress(harness.Name, outbound), ct);
            return new HarnessesInstallResult(StatusOf(harness));
        }
        catch (HarnessInstallException e)
        {
            throw ResourceErrors.HarnessInstallFailed(e.Harness, e.Reason, e.OutputTail);
        }
        finally
        {
            _installGate.Release();
        }
    }

    /// <summary>
    /// Статус по каталогу установки: нет указателя current — notInstalled; текущая версия не совпадает с закреплённой —
    /// installedOutdated (? решение дочки: сравнение на неравенство — старше или младше, ставим только закреплённую),
    /// иначе installed. Path — точка входа (.cmd); capabilities пусты: возможности харнеса известны после старта сессии.
    /// </summary>
    private HarnessStatus StatusOf(HarnessDefinition harness)
    {
        var paths = locator.Locate(harness);
        var state = paths is null ? HarnessState.NotInstalled
            : paths.Version == harness.Version ? HarnessState.Installed
            : HarnessState.InstalledOutdated;
        return new HarnessStatus(harness.Name, state, paths?.Version, paths?.EntryPoint, []);
    }
}
