using System.Text;
using Rharness.Adapters;
using Rharness.Adapters.Claude;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>Общее для тестов адаптера: спека запуска, чтение фикстур, прогон адаптера до конца потока.</summary>
internal static class AdapterTestRun
{
    public const string WorkingDirectory = @"C:\work\app";
    public const string SessionId = "s_test";

    public static RunSpec Spec(string? prompt = null, string? model = null, PermissionMode? mode = null) =>
        new(SessionId, @"C:\harness\claude.exe", [], WorkingDirectory, new Dictionary<string, string?>(), prompt, model, mode);

    /// <summary>Строки фикстуры (файл Fixtures/&lt;name&gt;) без пустых.</summary>
    public static IReadOnlyList<string> Fixture(string name) =>
        File.ReadAllLines(Path.Combine(FixturesDirectory(), name), Encoding.UTF8).Where(line => line.Length > 0).ToArray();

    /// <summary>Байты фикстуры (например, PNG для тестов вложений).</summary>
    public static byte[] FixtureBytes(string name) => File.ReadAllBytes(Path.Combine(FixturesDirectory(), name));

    public static async Task<(FakeHarnessProcess Process, List<SessionEvent> Events)> RunAsync(
        FakeProcessLauncher launcher,
        string? prompt = null,
        string? model = null,
        PermissionMode? mode = null)
    {
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(Spec(prompt, model, mode), TestContext.Current.CancellationToken);
        return (launcher.Process!, await CollectAsync(run.Events));
    }

    public static async Task<List<SessionEvent>> CollectAsync(IAsyncEnumerable<SessionEvent> events)
    {
        var list = new List<SessionEvent>();
        await foreach (var evt in events.WithCancellation(TestContext.Current.CancellationToken))
        {
            list.Add(evt);
        }

        return list;
    }

    /// <summary>Виды событий по порядку — сравнение последовательности одним Assert.</summary>
    public static string[] KindsOf(IEnumerable<SessionEvent> events) => events.Select(e => e.Kind).ToArray();

    public static T Single<T>(IEnumerable<SessionEvent> events)
        where T : SessionEvent => events.OfType<T>().Single();

    private static string FixturesDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "Fixtures");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("папка Fixtures не найдена вверх от " + AppContext.BaseDirectory);
    }
}
