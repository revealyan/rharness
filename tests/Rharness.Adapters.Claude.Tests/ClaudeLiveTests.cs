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
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(120);

    /// <summary>Условие SkipUnless (анализатор xUnit1054 требует свойство): тест идёт только с RHARNET_LIVE=1.</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable(Flag) == "1";

    [Fact(Skip = "живой тест: нужен RHARNET_LIVE=1", SkipUnless = nameof(Enabled), SkipType = typeof(ClaudeLiveTests))]
    public async Task ОтветьОднимСловом_TextDeltaИTurnEnd()
    {
        var cwd = Path.Combine(Path.GetTempPath(), "rharness-live-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cwd);
        var adapter = new ClaudeAdapter(new SystemProcessLauncher());
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Timeout);
        var events = new List<SessionEvent>();
        var initInfo = "init не пришёл";
        try
        {
            var spec = new RunSpec("s_live", "claude", [], cwd, new Dictionary<string, string?> { ["DISABLE_AUTOUPDATER"] = "1" }, "ответь одним словом");
            var run = await adapter.StartAsync(spec, timeout.Token);

            // харнес ждёт следующего сообщения, а не выходит: читаем до конца хода, потом закрываем сессию
            try
            {
                var init = await run.Init.WaitAsync(timeout.Token);
                initInfo = "init: model=" + init.Model + " cwd=" + init.Cwd + " version=" + init.Version;
                await foreach (var evt in run.Events.WithCancellation(timeout.Token))
                {
                    events.Add(evt);
                    if (evt is TurnEndEvent)
                    {
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
            {
                Assert.Fail("не дождались конца хода за " + Timeout + ": " + ex.Message + "\n" + initInfo + "\nсобытия:\n" + Report(events));
            }

            await adapter.DisposeAsync();
            await foreach (var evt in run.Events.WithCancellation(timeout.Token))
            {
                events.Add(evt);
            }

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
            TryDelete(cwd);
        }
    }

    private static string Report(IEnumerable<SessionEvent> events) =>
        string.Join("\n", events.Select(e => e.ToString()[..Math.Min(200, e.ToString().Length)]));

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // ребёнок харнеса ещё держит папку — не предмет живого теста
        }
    }
}
