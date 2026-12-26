using System.Text.Json;
using System.Text.RegularExpressions;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Mcp;

namespace Rharness.Supervisor.Skills;

/// <summary>
/// Разбор индекса навыков и выбор источника архива. Индекс — объект с <c>skills[]</c>; имя — <c>name</c> или <c>skillId</c>,
/// автор — <c>author</c> или владелец репозитория из <c>source</c>; записи без <c>id</c> пропускаются. Источник: <c>source</c>
/// с <c>://</c> — http-zip; локальный путь — каталог или zip; иначе <c>skillId</c> + <c>owner/repo</c> (skills.sh) — zipball
/// репозитория на GitHub с предпочтением каталога навыка.
/// </summary>
internal static class SkillsRegistryParser
{
    private static readonly Regex OwnerRepo = new(@"^(?<owner>[A-Za-z0-9_.-]+)/(?<repo>[A-Za-z0-9_.-]+)$", RegexOptions.Compiled);

    public static IndexedSkill[] Parse(JsonDocument document)
    {
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("skills", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        List<IndexedSkill> skills = [];
        foreach (var item in items.EnumerateArray())
        {
            if (Text(item, "id") is not { } id)
            {
                continue;
            }

            var skillId = Text(item, "skillId");
            var source = Text(item, "source");
            skills.Add(new IndexedSkill(
                new SkillRegistryEntry(id, Text(item, "name") ?? skillId ?? id, Text(item, "description"), Text(item, "version"), Text(item, "author") ?? source?.Split('/')[0], source),
                skillId,
                source));
        }

        return skills.ToArray();
    }

    public static SkillSource SourceOf(IFileSystem fileSystem, IndexedSkill skill)
    {
        if (skill.RawSource is { } source)
        {
            if (source.Contains("://", StringComparison.Ordinal))
            {
                return new SkillSource(SkillSource.HttpZip, source);
            }

            if (source.Contains('\\') || source.StartsWith('/') || source.StartsWith('.') || Path.IsPathRooted(source))
            {
                return fileSystem.DirectoryExists(source) ? new SkillSource(SkillSource.Directory, source) : new SkillSource(SkillSource.FileZip, source);
            }
        }

        if (skill.SkillId is { Length: > 0 } skillId && OwnerRepo.Match(skill.RawSource ?? string.Empty) is { Success: true } match)
        {
            return new SkillSource(SkillSource.HttpZip, string.Format(SkillsRegistryClient.GitHubZipball, match.Groups["owner"].Value, match.Groups["repo"].Value), skillId);
        }

        throw RegistryErrors.SkillInstallFailed(skill.Entry.Id, "noSource", "в индексе нет адреса архива");
    }

    public static bool Matches(SkillRegistryEntry entry, string query) =>
        entry.Id.Contains(query, StringComparison.OrdinalIgnoreCase)
        || (entry.Name?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
        || (entry.Description?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false);

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
