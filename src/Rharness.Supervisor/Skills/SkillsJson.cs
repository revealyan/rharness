using System.Text.Json.Serialization;
using System.Text.Json;

namespace Rharness.Supervisor.Skills;

/// <summary>
/// Строка <c>installed.json</c>: установленный навык и его состояние. <see cref="Prefer"/> — подкаталог навыка в архиве
/// репозитория (skills.sh), чтобы при повторной распаковке выбрать тот же навык.
/// </summary>
public sealed record SkillRecord(
    string Id,
    string Name,
    bool Enabled,
    string? Description = null,
    string? Version = null,
    string? Author = null,
    string? Source = null,
    DateTime? InstalledAt = null,
    string? Prefer = null);

/// <summary>Формат <c>installed.json</c>: версия + записи.</summary>
internal sealed record SkillsDocument(int Version, List<SkillRecord> Skills);

/// <summary>Формат <c>skills\registry.json</c>: адрес индекса навыков (шаблон с <c>{query}</c>); файла нет — индекс по умолчанию.</summary>
internal sealed record SkillsRegistryConfig(string? Url);

/// <summary>
/// Source-gen контекст блока Skills для собственных файлов (installed.json, registry.json): camelCase, читаемая
/// кириллица — как <c>AccountStoreJson.Files</c>.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SkillRecord))]
[JsonSerializable(typeof(SkillsDocument))]
[JsonSerializable(typeof(SkillsRegistryConfig))]
internal sealed partial class SkillsJson : JsonSerializerContext
{
    public static SkillsJson Files { get; } = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });
}
