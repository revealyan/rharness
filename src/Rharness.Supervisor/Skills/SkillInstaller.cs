using System.Net;
using System.Text;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Mcp;

namespace Rharness.Supervisor.Skills;

/// <summary>
/// Установка навыка: запись индекса → архив (<c>archives\</c>: скачивание http-zip с лимитом 50 МБ, копия локального zip
/// или zip из локального каталога) → распаковка в витрину <c>.claude\skills\&lt;id&gt;</c> → проверка <c>SKILL.md</c> →
/// имя и описание из frontmatter → <c>installed.json</c>. Любая неудача откатывает файлы и даёт -32044 <c>{id, reason, detail}</c>.
/// Toggle: включить — распаковать архив снова, выключить — убрать каталог.
/// </summary>
public sealed class SkillInstaller(IFileSystem fileSystem, SkillStore store, SkillsRegistryClient registry, Func<HttpClient> http)
{
    public static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(2);

    public const long MaximumBytes = 50L * 1024 * 1024;

    public async Task<SkillRecord> InstallAsync(string id, CancellationToken ct)
    {
        if (!SkillIds.IsValid(id))
        {
            throw RegistryErrors.SkillInstallFailed(id, "invalidId", "id: буквы, цифры, . _ - и /");
        }

        var (entry, source) = await registry.ResolveAsync(id, ct);
        var directoryName = SkillIds.DirectoryName(id);
        var archive = store.ArchiveOf(directoryName);
        var view = store.ViewOf(directoryName);
        try
        {
            store.EnsureDirectories();
            switch (source.Kind)
            {
                case SkillSource.HttpZip:
                    await DownloadAsync(source.Location, archive, ct);
                    break;
                case SkillSource.FileZip:
                    Copy(fileSystem.OpenRead(source.Location), archive);
                    break;
                default:
                    SkillArchive.BuildFromDirectory(fileSystem, source.Location, archive);
                    break;
            }

            SkillArchive.Extract(fileSystem, archive, view, source.Prefer);
            var (frontName, frontDescription) = SkillArchive.Frontmatter(fileSystem.ReadAllText(Path.Combine(view, SkillStore.SkillFile)));
            var record = new SkillRecord(id, frontName ?? directoryName, Enabled: true, frontDescription ?? entry.Description, entry.Version, entry.Author, entry.Source, DateTime.UtcNow, source.Prefer);
            store.Save(store.List().Where(other => other.Id != id).Append(record));
            return record;
        }
        catch (Exception e) when (e is InvalidDataException or HttpRequestException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw Failed(id, view, archive, e);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw Failed(id, view, archive, new TimeoutException("загрузка не завершилась за 2 мин"));
        }
    }

    public SkillRecord SetEnabled(string id, bool enabled)
    {
        var key = RegistryErrors.Require(id, "id");
        var record = store.Get(key) ?? throw RegistryErrors.NotFound(key, RegistryErrors.Skill);
        try
        {
            if (enabled)
            {
                store.EnsureDirectories();
                SkillArchive.Extract(fileSystem, store.ArchiveOf(SkillIds.DirectoryName(id)), store.ViewOf(SkillIds.DirectoryName(id)), record.Prefer);
            }
            else
            {
                fileSystem.DeleteDirectory(store.ViewOf(SkillIds.DirectoryName(id)));
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            throw Failed(key, store.ViewOf(SkillIds.DirectoryName(key)), store.ArchiveOf(SkillIds.DirectoryName(key)), e);
        }

        record = record with { Enabled = enabled };
        store.Save(store.List().Select(other => other.Id == key ? record : other));
        return record;
    }

    public void Remove(string id)
    {
        var key = RegistryErrors.Require(id, "id");
        _ = store.Get(key) ?? throw RegistryErrors.NotFound(key, RegistryErrors.Skill);
        var directoryName = SkillIds.DirectoryName(key);
        fileSystem.DeleteDirectory(store.ViewOf(directoryName));
        fileSystem.DeleteFile(store.ArchiveOf(directoryName));
        store.Save(store.List().Where(other => other.Id != key));
    }

    /// <summary>Скачивает архив в файл с лимитом размера; код не 2xx — как сбой сети.</summary>
    private async Task DownloadAsync(string url, string archive, CancellationToken ct)
    {
        using var client = http();
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limited.CancelAfter(DownloadTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("user-agent", "rharness");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limited.Token);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(limited.Token);
        using var output = fileSystem.OpenWrite(archive);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, limited.Token)) > 0)
        {
            total += read;
            if (total > MaximumBytes)
            {
                throw new InvalidDataException($"архив больше {MaximumBytes / 1024 / 1024} МБ");
            }

            output.Write(buffer, 0, read);
        }
    }

    private void Copy(Stream source, string archive)
    {
        using var input = source;
        using var output = fileSystem.OpenWrite(archive);
        input.CopyTo(output);
    }

    /// <summary>Откат (каталог витрины и архив убраны) и ошибка канала.</summary>
    private RpcException Failed(string id, string view, string archive, Exception reason)
    {
        fileSystem.DeleteDirectory(view);
        fileSystem.DeleteFile(archive);
        return RegistryErrors.SkillInstallFailed(id, reason switch
        {
            InvalidDataException => "invalidArchive",
            HttpRequestException => "network",
            TimeoutException => "timeout",
            UnauthorizedAccessException => "accessDenied",
            _ => "io",
        }, Tail(reason.Message));
    }

    /// <summary>Хвост сообщения — как у вывода процессов: причина одной фразой, не весь ответ сервера.</summary>
    private static string Tail(string message) => message.Length <= 300 ? message : "…" + message[^300..];
}
