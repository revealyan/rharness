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

    /// <summary>R0.4, статус-бар (features 1.25): автокомпакт — то же <c>system/compact_boundary</c>, <c>trigger: "auto"</c>
    /// (значение сверено по CLI 2.1.229: компакция вызывается с <c>trigger:"auto"</c>; живьём дождаться автокомпакта дорого).</summary>
    [Fact]
    public async Task АвтоКомпакт_ТриггерAuto_МетаданныеТеЖе()
    {
        var boundary = """{"type":"system","subtype":"compact_boundary","session_id":"s","uuid":"u","compact_metadata":{"trigger":"auto","pre_tokens":367000,"post_tokens":12000,"cumulative_dropped_tokens":355000,"duration_ms":41000}}""";
        var result = """{"type":"result","subtype":"success","is_error":false,"num_turns":0,"stop_reason":null,"duration_ms":41020,"result":"","session_id":"s","usage":{"input_tokens":12100,"output_tokens":0}}""";
        var (_, events) = await AdapterTestRun.RunAsync(new FakeProcessLauncher(0, "", AdapterTestRun.Fixture("text-turn.jsonl")[0], boundary, result));

        var auto = AdapterTestRun.Single<CompactBoundaryEvent>(events);
        Assert.Equal((CompactTrigger.Auto, 367000, 12000, 41000), (auto.Trigger, auto.PreTokens, auto.PostTokens, auto.DurationMs));
        Assert.Equal(12100, AdapterTestRun.Single<UsageEvent>(events).ContextUsedTokens); // счётчик контекста после компакции — из следующего usage
    }

    [Fact]
    public void Capabilities_Claude_ОбъявляетSlashCommands()
    {
        Assert.Contains(Capabilities.SlashCommandsCap, ClaudeCapabilities.All.Names());
        Assert.DoesNotContain(Capabilities.SlashCommandsCap, Capabilities.None.Names());
    }
}
