using System.Net;
using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Mcp;

namespace Rharness.Supervisor.Skills;

/// <summary>Откуда брать архив навыка: http-zip (в т.ч. GitHub zipball репозитория), локальный zip или локальный каталог.</summary>
public sealed record SkillSource(string Kind, string Location, string? Prefer = null)
{
    public const string HttpZip = "httpZip";

    public const string FileZip = "fileZip";

    public const string Directory = "directory";
}

/// <summary>Запись индекса как есть: DTO для канала плюс поля, по которым скачиваем (skillId и исходный source skills.sh).</summary>
internal sealed record IndexedSkill(SkillRegistryEntry Entry, string? SkillId, string? RawSource);

/// <summary>
/// Индекс навыков. Единого публичного индекса нет (ни в Perimeter, ни в Claude Code) — поэтому источник настраиваемый:
/// <c>skills\registry.json</c> <c>{"url": "шаблон с {query}"}</c>, по умолчанию поиск skills.sh
/// (<c>https://skills.sh/api/search?q={query}</c>); навык оттуда — zipball репозитория на GitHub. Собственный индекс — тот же
/// JSON, но <c>source</c> записи — адрес zip или локальный путь (разбор — <see cref="SkillsRegistryParser"/>). Кэш ответа
/// 5 минут, таймаут 10 с; любая неудача — -32043 <c>{reason, detail}</c>, незнакомый id — -32041.
/// </summary>
public sealed class SkillsRegistryClient(IFileSystem fileSystem, IPathProvider paths, Func<HttpClient> http, TimeSpan? timeout = null, Func<DateTimeOffset>? clock = null)
{
    public const string DefaultIndexUrl = "https://skills.sh/api/search?q={query}";

    public const string RegistryFileName = "registry.json";

    public const string QueryPlaceholder = "{query}";

    public const string GitHubZipball = "https://api.github.com/repos/{0}/{1}/zipball";

    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    private readonly TimeSpan timeout = timeout ?? TimeSpan.FromSeconds(10);

    private readonly Func<DateTimeOffset> clock = clock ?? (() => DateTimeOffset.UtcNow);

    private readonly object gate = new();

    private (DateTimeOffset At, string Url, IndexedSkill[] Skills)? cache;

    public string RegistryFile => Path.Combine(paths.Root, SkillStore.DirectoryName, RegistryFileName);

    /// <summary>Адрес индекса: из registry.json (если задан), иначе skills.sh.</summary>
    public string IndexUrl =>
        fileSystem.FileExists(RegistryFile) && JsonSerializer.Deserialize(fileSystem.ReadAllText(RegistryFile), SkillsJson.Files.SkillsRegistryConfig)?.Url is { Length: > 0 } url ? url : DefaultIndexUrl;

    public async Task<SkillRegistryEntry[]> SearchAsync(string? query, CancellationToken ct)
    {
        var (url, skills) = await FetchAsync(IndexUrl, query, ct);
        IndexedSkill[] filtered = url.Contains(QueryPlaceholder, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(query)
            ? skills
            : skills.Where(skill => SkillsRegistryParser.Matches(skill.Entry, query!)).ToArray(); // индекс без поиска — фильтруем сами
        return filtered.Select(skill => skill.Entry).ToArray();
    }

    /// <summary>Запись по id и откуда её качать; id нет в индексе — -32041 kind skill.</summary>
    public async Task<(SkillRegistryEntry Entry, SkillSource Source)> ResolveAsync(string id, CancellationToken ct)
    {
        var (_, skills) = await FetchAsync(IndexUrl, id.Split('/')[^1], ct);
        var found = skills.FirstOrDefault(skill => skill.Entry.Id == id) ?? throw RegistryErrors.NotFound(id, RegistryErrors.Skill);
        return (found.Entry, SkillsRegistryParser.SourceOf(fileSystem, found));
    }

    private async Task<(string Url, IndexedSkill[] Skills)> FetchAsync(string template, string? query, CancellationToken ct)
    {
        var url = template.Replace(QueryPlaceholder, Uri.EscapeDataString(query ?? string.Empty), StringComparison.Ordinal);
        lock (gate)
        {
            if (cache is { } cached && cached.Url == url && clock() - cached.At < CacheTtl)
            {
                return (url, cached.Skills);
            }
        }

        IndexedSkill[] skills;
        try
        {
            using var client = http();
            using var limited = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limited.CancelAfter(timeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("accept", McpRegistryClient.AcceptHeader);
            request.Headers.TryAddWithoutValidation("user-agent", "rharness");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limited.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw RegistryErrors.SkillsRegistryUnavailable($"http{(int)response.StatusCode}", response.ReasonPhrase);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(limited.Token);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: limited.Token);
            skills = SkillsRegistryParser.Parse(document);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw RegistryErrors.SkillsRegistryUnavailable("timeout", $"нет ответа за {timeout.TotalSeconds:0.#} с");
        }
        catch (HttpRequestException e)
        {
            throw RegistryErrors.SkillsRegistryUnavailable("network", e.Message);
        }
        catch (JsonException e)
        {
            throw RegistryErrors.SkillsRegistryUnavailable("invalidResponse", e.Message);
        }

        lock (gate)
        {
            cache = (clock(), url, skills);
        }

        return (url, skills);
    }
}
