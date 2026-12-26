using System.Net;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Mcp;

namespace Rharness.Supervisor.Skills;

/// <summary>
/// Установка навыка: запись индекса → архив (<c>archives\</c>: скачивание http-zip — <see cref="SkillDownloader"/>, копия
/// локального zip или zip из локального каталога) → распаковка в витрину <c>.claude\skills\&lt;id&gt;</c> → проверка
/// <c>SKILL.md</c> → имя и описание из frontmatter → <c>installed.json</c>. Любая неудача откатывает файлы и даёт
/// -32044 <c>{id, reason, detail}</c>. Toggle: включить — распаковать архив снова, выключить — убрать каталог.
/// </summary>
public sealed class SkillInstaller(IFileSystem fileSystem, SkillStore store, SkillsRegistryClient registry, Func<HttpClient> http)
{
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
                    await SkillDownloader.DownloadAsync(fileSystem, http, source.Location, archive, ct);
                    break;
                case SkillSource.FileZip:
                    using (var input = fileSystem.OpenRead(source.Location))
                    using (var output = fileSystem.OpenWrite(archive))
                    {
                        input.CopyTo(output);
                    }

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
                SkillArchive.Extract(fileSystem, store.ArchiveOf(SkillIds.DirectoryName(key)), store.ViewOf(SkillIds.DirectoryName(key)), record.Prefer);
            }
            else
            {
                fileSystem.DeleteDirectory(store.ViewOf(SkillIds.DirectoryName(key)));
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
        }, reason.Message.Length <= 300 ? reason.Message : "…" + reason.Message[^300..]); // хвост сообщения, не весь ответ сервера
    }
}
