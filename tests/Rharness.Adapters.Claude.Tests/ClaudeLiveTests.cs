using Rharness.Adapters;
using Rharness.Adapters.Claude;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>
/// Живая сессия с настоящим <c>claude</c> из PATH: «ответь одним словом» → есть textDelta и turnEnd.
/// Идёт только с RHARNET_LIVE=1 (по умолчанию skip): тратит запросы и зависит от логина на машине.
/// </summary>
public class ClaudeLiveTests
{
    private const string Flag = "RHARNET_LIVE";
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    /// <summary>Условие SkipUnless (анализатор xUnit1054 требует свойство): тест идёт только с RHARNET_LIVE=1.</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable(Flag) == "1";

    [Fact(Skip = "живой тест: нужен RHARNET_LIVE=1", SkipUnless = nameof(Enabled), SkipType = typeof(ClaudeLiveTests))]
    public async Task ОтветьОднимСловом_TextDeltaИTurnEnd()
    {
        var cwd = Path.Combine(Path.GetTempPath(), "rharness-live-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cwd);
        var adapter = new ClaudeAdapter(new SystemProcessLauncher());
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(Timeout);
            var spec = new RunSpec("s_live", "claude", [], cwd, new Dictionary<string, string?> { ["DISABLE_AUTOUPDATER"] = "1" }, "ответь одним словом");
            var run = await adapter.StartAsync(spec, timeout.Token);
            var init = await run.Init.WaitAsync(timeout.Token);
            var events = new List<SessionEvent>();

            // харнес ждёт следующего сообщения, а не выходит: читаем до конца хода, потом закрываем сессию
            await foreach (var evt in run.Events.WithCancellation(timeout.Token))
            {
                events.Add(evt);
                if (evt is TurnEndEvent)
                {
                    break;
                }
            }

            await adapter.DisposeAsync();
            await foreach (var evt in run.Events.WithCancellation(timeout.Token))
            {
                events.Add(evt);
            }

            Assert.False(string.IsNullOrEmpty(init.Model));
            Assert.Contains(events, e => e is TextDeltaEvent { Text.Length: > 0 });
            Assert.Contains(events, e => e is TurnEndEvent { StopReason: StopReason.EndTurn });
            Assert.Contains(events, e => e is UsageEvent);
            Assert.DoesNotContain(events, e => e is ErrorEvent);
            Assert.Equal(SessionEndReason.Closed, events.OfType<SessionEndEvent>().Last().Reason);
            Assert.Equal(Enumerable.Range(1, events.Count).Select(i => (long)i), events.Select(e => e.Seq));
        }
        finally
        {
            await adapter.DisposeAsync();
            Directory.Delete(cwd, recursive: true);
        }
    }
}
