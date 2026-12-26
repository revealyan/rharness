namespace Rharness.Protocol;

/// <summary>
/// Запись индекса навыков (skills). <see cref="Id"/> — непрозрачный идентификатор в индексе (для skills.sh —
/// <c>owner/repo/skill</c>), <see cref="Source"/> — откуда навык (репозиторий или адрес), <see cref="Author"/> — автор.
/// </summary>
public sealed record SkillRegistryEntry(
    string Id,
    string Name,
    string? Description = null,
    string? Version = null,
    string? Author = null,
    string? Source = null);

/// <summary><c>params</c> <c>skills/registry</c>: поиск по индексу; null/пусто — популярное.</summary>
public sealed record SkillsRegistryParams(string? Query = null);

/// <summary>Установленный навык: <see cref="Path"/> — каталог с <c>SKILL.md</c>, <see cref="Enabled"/> — подаётся ли сессиям.</summary>
public sealed record SkillInfo(
    string Id,
    string Name,
    bool Enabled,
    string? Description = null,
    string? Version = null,
    string? Source = null,
    string? Path = null);

/// <summary><c>result</c> <c>skills/list</c>.</summary>
public sealed record SkillsListResult(IReadOnlyList<SkillInfo> Skills);

/// <summary><c>params</c> <c>skills/install</c> (id из индекса), <c>skills/remove</c>.</summary>
public sealed record SkillIdParams(string Id);

/// <summary><c>params</c> <c>skills/toggle</c>: <see cref="Enabled"/> обязателен (null — ошибка, а не «выключить»).</summary>
public sealed record SkillsToggleParams(string Id, bool? Enabled = null);
