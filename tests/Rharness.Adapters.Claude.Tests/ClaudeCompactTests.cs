using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>
/// R0.6: <c>/compact</c> из stdin — поток живого прогона 2.1.229 (Fixtures/compact.jsonl): <c>status compacting</c> →
/// <c>status compact_result</c> → повторный init (игнорируется) → <c>system/compact_boundary</c> → <c>user</c>-строки
/// (саммари, <c>local-command-stdout</c>; контент — строка, не tool_result) → <c>result</c> с <c>num_turns: 0</c>.
/// Ожидаем одно новое событие <c>compactBoundary</c> и обычные usage/turnEnd.
/// </summary>
public class ClaudeCompactTests
{
    [Fact]
    public async Task CompactBoundary_МетаданныеИзCompactMetadata_ОстальноеКакОбычныйХод()
    {
        var (_, events) = await AdapterTestRun.RunAsync(new FakeProcessLauncher(AdapterTestRun.Fixture("compact.jsonl")));

        Assert.Equal(
            [Kinds.ProcessState, Kinds.CompactBoundary, Kinds.Usage, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd],
            AdapterTestRun.KindsOf(events));
        var boundary = AdapterTestRun.Single<CompactBoundaryEvent>(events);
        Assert.Equal((CompactTrigger.Manual, 27668, 4320, 28835), (boundary.Trigger, boundary.PreTokens, boundary.PostTokens, boundary.DurationMs));
        Assert.Equal(StopReason.EndTurn, AdapterTestRun.Single<TurnEndEvent>(events).StopReason);
        Assert.Equal(5100, AdapterTestRun.Single<UsageEvent>(events).ContextUsedTokens);
    }

    [Fact]
    public void Capabilities_Claude_ОбъявляетSlashCommands()
    {
        Assert.Contains(Capabilities.SlashCommandsCap, ClaudeCapabilities.All.Names());
        Assert.DoesNotContain(Capabilities.SlashCommandsCap, Capabilities.None.Names());
    }
}
