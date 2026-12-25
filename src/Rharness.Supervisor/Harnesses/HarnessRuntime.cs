using System.Net.Http;
using System.Security.Cryptography;

namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// Приватный портабельный Node для Windows x64 (АДР-005): <c>runtime\node\&lt;версия&gt;\node.exe</c>.
/// Ставится один раз: скачивание zip с nodejs.org → проверка SHA256 → распаковка → файл-маркер с контрольной суммой.
/// «Уже установлено» = маркер с той же суммой и node.exe на месте; иначе каталог пересоздаётся.
/// </summary>
/// <param name="httpClientFactory">Фабрика HttpClient: по клиенту на вызов, клиент освобождаем; таймаут задаёт фабрика.</param>
public sealed class HarnessRuntime(
    IPathProvider paths,
    IFileSystem fileSystem,
    Func<HttpClient> httpClientFactory,
    NodeRelease? release = null)
{
    /// <summary>Имя «харнеса» в ошибке установки, пока установщик не переупаковал её на имя харнеса.</summary>
    public const string RuntimeName = "node";

    /// <summary>Маркер в каталоге runtime; внутри — SHA256 архива, из которого он распакован.</summary>
    public const string MarkerFileName = ".rharness-runtime";

    private const int DownloadPercentMax = 40;
    private const int UnpackPercent = 45;
    private const int ChunkSize = 64 * 1024;

    public NodeRelease Release { get; } = release ?? NodeRelease.Pinned;

    public string InstallDirectory => Path.Combine(paths.Root, "runtime", "node", Release.Version);

    public string NodeExecutable => Path.Combine(InstallDirectory, "node.exe");

    /// <summary>npm из комплекта Node: <c>node_modules\npm\bin\npm-cli.js</c>.</summary>
    public string NpmCliPath => Path.Combine(InstallDirectory, "node_modules", "npm", "bin", "npm-cli.js");

    public bool IsInstalled() =>
        fileSystem.FileExists(NodeExecutable)
        && string.Equals(ReadMarker(), Release.Sha256, StringComparison.OrdinalIgnoreCase);

    /// <summary>Скачивает и распаковывает Node, если его ещё нет; отчётывает шаги DownloadRuntime и UnpackRuntime.</summary>
    public async Task EnsureInstalledAsync(IProgress<InstallProgress> progress, CancellationToken cancellationToken)
    {
        if (IsInstalled())
        {
            return;
        }

        var zipPath = InstallDirectory + ".zip";
        fileSystem.CreateDirectory(Path.GetDirectoryName(InstallDirectory)!);
        fileSystem.DeleteDirectory(InstallDirectory);
        try
        {
            await DownloadAsync(zipPath, progress, cancellationToken);
            await VerifyChecksumAsync(zipPath);
            progress.Report(new InstallProgress(InstallStep.UnpackRuntime, UnpackPercent, $"Распаковка Node {Release.Version}…"));
            fileSystem.CreateDirectory(InstallDirectory);
            fileSystem.ExtractZip(zipPath, InstallDirectory, Release.ArchiveRoot);
            if (!fileSystem.FileExists(NodeExecutable))
            {
                throw new HarnessInstallException(RuntimeName, $"После распаковки {Release.ArchiveFileName} не найден {NodeExecutable}.");
            }

            fileSystem.WriteAllText(MarkerPath, Release.Sha256);
        }
        finally
        {
            fileSystem.DeleteFile(zipPath);
        }
    }

    private async Task DownloadAsync(string zipPath, IProgress<InstallProgress> progress, CancellationToken cancellationToken)
    {
        try
        {
            using var client = httpClientFactory();
            using var response = await client.GetAsync(Release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            var message = $"Скачивание Node {Release.Version} с nodejs.org…";
            progress.Report(new InstallProgress(InstallStep.DownloadRuntime, 0, message, 0, total));
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var target = fileSystem.OpenWrite(zipPath);
            var buffer = new byte[ChunkSize];
            long received = 0;
            int percent = -1, read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                received += read;
                var next = total is > 0 ? (int)(received * DownloadPercentMax / total) : 1;
                if (next == percent)
                {
                    continue;
                }

                percent = next;
                progress.Report(new InstallProgress(InstallStep.DownloadRuntime, percent, message, received, total));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            var reason = ex is TaskCanceledException ? "время ожидания истекло" : ex.Message;
            throw new HarnessInstallException(
                RuntimeName,
                $"Не удалось скачать Node {Release.Version} с nodejs.org: {reason}. Проверьте подключение к сети и настройки прокси.",
                HarnessInstallException.Tail(InnerMessages(ex)),
                ex);
        }
    }

    private async Task VerifyChecksumAsync(string zipPath)
    {
        string actual;
        await using (var stream = fileSystem.OpenRead(zipPath))
        {
            actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, CancellationToken.None));
        }

        if (!string.Equals(actual, Release.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new HarnessInstallException(
                RuntimeName,
                $"Контрольная сумма {Release.ArchiveFileName} не совпала: ожидалась {Release.Sha256}, получена {actual}. Скачанный файл удалён — попробуйте ещё раз.");
        }
    }

    private string MarkerPath => Path.Combine(InstallDirectory, MarkerFileName);

    private string? ReadMarker() => fileSystem.FileExists(MarkerPath) ? fileSystem.ReadAllText(MarkerPath).Trim() : null;

    /// <summary>Сообщения вложенных исключений через «←»; само верхнее сообщение уже входит в причину.</summary>
    private static string InnerMessages(Exception exception)
    {
        var messages = new List<string>();
        for (var inner = exception.InnerException; inner is not null; inner = inner.InnerException)
        {
            messages.Add(inner.Message);
        }

        return string.Join(" ← ", messages);
    }
}
