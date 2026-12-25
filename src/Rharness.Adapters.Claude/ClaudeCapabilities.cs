using Rharness.Adapters;

namespace Rharness.Adapters.Claude;

/// <summary>
/// Что отдаёт Claude Code в машинном режиме stream-json (docs/protocol.md, раздел 8): всё.
/// Адаптер объявляет возможности по факту, а не по списку инструментов из init: thinking и usage —
/// из сообщений <c>assistant</c>/<c>result</c>, fileEdit и command — из <c>tool_use</c>, approval —
/// из control-запросов <c>can_use_tool</c>, interrupt — из control-протокола, resume — флаг <c>--resume</c>
/// (проверено на 2.1.229: тот же session_id в init, контекст сохранён; init без хода не приходит),
/// slashCommands — slash-команды (<c>/compact</c>, <c>/model</c>, <c>/cost</c>) как сообщения stream-json
/// исполняет сам CLI (проверено на 2.1.229: <c>/compact</c> → <c>system/compact_boundary</c>).
/// </summary>
public static class ClaudeCapabilities
{
    public static readonly Capabilities All = new(
        Thinking: true,
        Usage: true,
        FileEdit: true,
        Command: true,
        Approval: true,
        Interrupt: true,
        Resume: true,
        SlashCommands: true);
}
