using Rharness.Adapters;

namespace Rharness.Adapters.Codex;

/// <summary>
/// Что отдаёт Codex app-server (docs/protocol.md, раздел 8): thinking — дельты <c>item/reasoning/*</c>; usage —
/// <c>thread/tokenUsage/updated</c> с окном модели; fileEdit — элементы <c>fileChange</c> с диффами; command —
/// <c>commandExecution</c>; approval — входящие запросы <c>item/*/requestApproval</c>; interrupt — <c>turn/interrupt</c>;
/// resume — <c>thread/resume</c> по id из thread/start. Slash-команд нет: у app-server их нет в stdin
/// (<c>/compact</c> там — метод thread/compact/start, не команда; стикер задач — R0.6 — позже).
/// </summary>
public static class CodexCapabilities
{
    public static readonly Capabilities All = new(
        Thinking: true,
        Usage: true,
        FileEdit: true,
        Command: true,
        Approval: true,
        Interrupt: true,
        Resume: true,
        SlashCommands: false);
}
