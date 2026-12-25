using Rharness.Presentation.Updates;
using Velopack;
using Velopack.Sources;

namespace Rharness.Desktop.Updates;

/// <summary>
/// <see cref="IUpdater"/> поверх Velopack <see cref="UpdateManager"/> (задача 15): источник — GitHub Releases
/// <c>revealyan/rharness</c> (стабильные), дельты подбирает сам Velopack. Локальная проверка без GitHub — переменная
/// окружения <c>RHARNESS_UPDATE_SOURCE</c>: каталог релизов (<c>vpk pack --outputDir</c>, читается как <see cref="SimpleFileSource"/>)
/// или http(s)-адрес ленты. Не установленная копия (zip, dotnet run) — <see cref="IsInstalled"/> false, версия из сборки.
/// </summary>
public sealed class VelopackUpdater : IUpdater
{
    public const string GitHubRepository = "https://github.com/revealyan/rharness";

    public const string LocalSourceVariable = "RHARNESS_UPDATE_SOURCE";

    private readonly UpdateManager _manager;

    /// <summary>Результаты проверок по версиям: <c>DownloadUpdatesAsync</c> нужен родной <see cref="UpdateInfo"/>.</summary>
    private readonly Dictionary<string, UpdateInfo> _checked = new(StringComparer.Ordinal);

    public VelopackUpdater()
        : this(new UpdateManager(CreateSource()))
    {
    }

    public VelopackUpdater(UpdateManager manager)
    {
        _manager = manager;
    }

    private static IUpdateSource CreateSource()
    {
        var local = Environment.GetEnvironmentVariable(LocalSourceVariable);
        if (!string.IsNullOrWhiteSpace(local))
        {
            return local.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || local.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? new SimpleWebSource(local)
                : new SimpleFileSource(new DirectoryInfo(local)); // локальный сценарий обновления без GitHub
        }

        return new GithubSource(GitHubRepository, accessToken: null, prerelease: false);
    }

    public bool IsInstalled => _manager.IsInstalled;

    /// <summary>Версия установленной копии (Velopack) либо сборки — «0.1.0», для вкладки «О программе».</summary>
    public string CurrentVersion
    {
        get
        {
            if (_manager.CurrentVersion is { } installed)
            {
                return installed.ToString();
            }

            var version = typeof(VelopackUpdater).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
            return $"{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    public AvailableUpdate? PendingUpdate =>
        _manager.UpdatePendingRestart is { } pending ? new AvailableUpdate(pending.Version.ToString(), pending.NotesMarkdown) : null;

    public async Task<AvailableUpdate?> CheckAsync(CancellationToken ct = default)
    {
        var info = await _manager.CheckForUpdatesAsync().ConfigureAwait(false); // не установлено — NotInstalledException
        if (info is null)
        {
            return null;
        }

        var update = new AvailableUpdate(info.TargetFullRelease.Version.ToString(), info.TargetFullRelease.NotesMarkdown);
        _checked[update.Version] = info;
        return update;
    }

    public async Task DownloadAsync(AvailableUpdate update, IProgress<int> progress, CancellationToken ct = default)
    {
        if (!_checked.TryGetValue(update.Version, out var info))
        {
            // скачали в прошлый раз — UpdateInfo собираем из локального пакета
            if (_manager.UpdatePendingRestart is not { } pending || pending.Version.ToString() != update.Version)
            {
                throw new InvalidOperationException($"Обновление {update.Version} не найдено — проверьте обновления ещё раз.");
            }

            info = new UpdateInfo(pending, isDowngrade: false);
        }

        await _manager.DownloadUpdatesAsync(info, progress.Report, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Перезапуск через Velopack: <see cref="UpdateManager.ApplyUpdatesAndRestart(VelopackAsset?, string[]?)"/> запускает
    /// Update.exe (дождётся выхода процесса, применит пакет, поднимет приложение) и завершает нас. Вызывать после того,
    /// как оболочка освободила супервизора (<see cref="UpdateViewModel.Restarting"/>).
    /// </summary>
    public void ApplyAndRestart() => _manager.ApplyUpdatesAndRestart(_manager.UpdatePendingRestart);
}
