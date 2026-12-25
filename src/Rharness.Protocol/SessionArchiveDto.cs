namespace Rharness.Protocol;

/// <summary>
/// <c>params</c> запроса <c>session/list</c> (R0.3). По умолчанию архивные сессии не возвращаются — их показывает
/// переключатель «Архив» в сайдбаре, запросив список с <see cref="IncludeArchived"/>.
/// </summary>
/// <param name="IncludeArchived">true — вместе с сессиями в архиве (<c>archived: true</c>).</param>
public sealed record SessionListParams(bool IncludeArchived = false);

/// <summary>
/// <c>params</c> запроса <c>session/archive</c> (features 2.12, 4.40): убрать строку из списка (история остаётся,
/// читается <c>session/history</c>) или вернуть. Живую сессию заархивировать нельзя — сначала закрыть (-32602 <c>reason: live</c>).
/// </summary>
public sealed record SessionArchiveParams(string SessionId, bool Archived);
