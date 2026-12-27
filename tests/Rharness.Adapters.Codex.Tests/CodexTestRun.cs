using System.Text.Json;
using Rharness.Adapters;
using Rharness.Adapters.Codex;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex.Tests;

/// <summary>Общее для тестов адаптера Codex: спека запуска, запуск с рукопожатием, чтение потока до конца, разбор кадров stdin.</summary>
internal static class CodexTestRun
{
    public const string WorkingDirectory = @"C:\work\app";
    public const string SessionId = "s_codex";
    public const string ThreadId = "thr_abc";

    public static RunSpec Spec(string? prompt = null, string? model = null, PermissionMode? mode = null, string? resumeId = null,
        IReadOnlyList<Attachment>? attachments = null) =>
        new(SessionId, @"C:\harness\node.exe", [@"C:\harness\codex.js"], WorkingDirectory, new Dictionary<string, string?>(), prompt, model, mode, resumeId, attachments);

    /// <summary>Запуск с рукопожатием по документации: init завершён, первый промпт (если есть) ушёл ходом.</summary>
    public static async Task<(FakeAppServerLauncher Launcher, CodexAdapter Adapter, HarnessRun Run, HarnessInit Init)> StartAsync(
        RunSpec spec, string? approvalPolicy = null, string? sandbox = null, string stderr = "")
    {
        var launcher = new FakeAppServerLauncher(stderr) { Server = { Respond = line => FakeAppServer.Handshake(line, approvalPolicy: approvalPolicy, sandbox: sandbox) } };
        var adapter = new CodexAdapter(launcher, "0.3.1");
        var run = await adapter.StartAsync(spec, TestContext.Current.CancellationToken);
        var init = await run.Init.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        return (launcher, adapter, run, init);
    }

    /// <summary>Кадры stdin, разобранные по порядку: у метода — params, у ответа — id.</summary>
    public static List<JsonElement> Frames(FakeAppServer server) =>
        server.Requests.Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToList();

    /// <summary>Кадр stdin с методом или Undefined, если его не было.</summary>
    public static JsonElement Frame(FakeAppServer server, string method) =>
        Frames(server).FirstOrDefault(f => f.String("method") == method);

    /// <summary>Ждать кадр stdin с методом (мапперы пишут асинхронно); Undefined — не дождались за 5 с.</summary>
    public static async Task<JsonElement> WaitForFrameAsync(FakeAppServer server, string method)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var frame = Frame(server, method);
            if (frame.ValueKind != JsonValueKind.Undefined)
            {
                return frame;
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        return Frame(server, method);
    }

    /// <summary>Ждать ответ адаптера на запрос харнеса: строка stdin с <c>"id":&lt;idRaw&gt;</c> и без method.</summary>
    public static async Task<JsonElement> WaitForResponseAsync(FakeAppServer server, string idRaw)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var line = server.Requests.FirstOrDefault(r => r.Contains("\"id\":" + idRaw + ",") && !r.Contains("\"method\""));
            if (line is not null)
            {
                return JsonDocument.Parse(line).RootElement.Clone();
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("ответ с id " + idRaw + " не пришёл в stdin");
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

    /// <summary>Дождаться, пока насос обработает n событий (каждое уходит в канал сразу).</summary>
    public static async Task<List<SessionEvent>> TakeAsync(IAsyncEnumerable<SessionEvent> events, int count)
    {
        var list = new List<SessionEvent>();
        await foreach (var evt in events.WithCancellation(TestContext.Current.CancellationToken))
        {
            list.Add(evt);
            if (list.Count == count)
            {
                break;
            }
        }

        return list;
    }

    public static string[] KindsOf(IEnumerable<SessionEvent> events) => events.Select(e => e.Kind).ToArray();

    public static T Single<T>(IEnumerable<SessionEvent> events)
        where T : SessionEvent => events.OfType<T>().Single();
}
