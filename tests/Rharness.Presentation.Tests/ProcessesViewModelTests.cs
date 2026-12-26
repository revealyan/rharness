using System.Text.Json.Serialization.Metadata;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Панель «Процессы и порты» (R0.6b): активация → list/ports/watch, снимки → дерево по parentPid, деактивация → unwatch,
/// смерть харнеса, смена id и «не Windows» — строкой состояния.</summary>
public class ProcessesViewModelTests
{
    private const string List =
        """{"processes":[{"pid":44128,"parentPid":51580,"name":"claude.exe","sessionId":"s_1","startTime":"2026-12-26T09:34:53.218Z","workingSetMb":368.9,"cpuMs":93},{"pid":41976,"parentPid":44128,"name":"bash.exe","sessionId":"s_1","workingSetMb":7},{"pid":35572,"parentPid":41976,"name":"bash.exe","sessionId":"s_1","workingSetMb":12.5,"cpuMs":0},{"pid":32956,"parentPid":35572,"name":"powershell.exe","sessionId":"s_1","workingSetMb":72.5},{"pid":14376,"parentPid":44128,"name":"conhost.exe","sessionId":"s_1","workingSetMb":9.7}]}""";

    private const string Ports =
        """{"ports":[{"protocol":"tcp","address":"0.0.0.0","port":18765,"pid":32956,"sessionId":"s_1","name":"powershell.exe"},{"protocol":"udp","address":"::","port":5353,"pid":41976,"sessionId":"s_1","name":"bash.exe"}]}""";

    [Fact]
    public async Task Активация_СписокПортыПодписка_СнимкиСтроятДерево_ДеактивацияГасит()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.ProcessList, List);
            s.On(Methods.PortsList, Ports);
            s.On(Methods.ProcessWatch, "{}");
            s.On(Methods.ProcessUnwatch, "{}");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var processes = new ProcessesViewModel(app.Client!, SynchronousDispatcher.Instance, () => "s_1");
        Assert.Equal("Снимаем…", processes.StatusText);

        processes.Activate();
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.ProcessWatch) == 1);
        var watch = PresentationTest.Params(supervisor.Request(Methods.ProcessWatch), ProtocolJson.Wire.ProcessWatchParams);
        Assert.Equal(("s_1", 2000), (watch.SessionId, watch.IntervalMs));
        Assert.Equal(["44128", "41976", "35572", "32956", "14376"], processes.Rows.Select(row => row.Pid.ToString()).ToArray()); // корень без родителя в списке, дети DFS
        Assert.Equal([0, 1, 2, 3, 1], processes.Rows.Select(row => row.Depth).ToArray());
        Assert.Equal(("0,9 %", "368,9 МБ"), (processes.Rows[0].CpuText, processes.Rows[0].MemoryText));
        Assert.Equal(("—", "7 МБ"), (processes.Rows[1].CpuText, processes.Rows[1].MemoryText)); // один замер — cpuMs нет
        Assert.Equal("0 %", processes.Rows[2].CpuText);
        Assert.Equal("5 процессов · 2 порта", processes.StatusText);
        Assert.Equal(("TCP", "0.0.0.0:18765", "http://localhost:18765/", true), (processes.Ports[0].ProtocolText, processes.Ports[0].Display, processes.Ports[0].Url, processes.Ports[0].IsLink));
        Assert.False(processes.Ports[1].IsLink); // UDP — не ссылка

        processes.Activate(); // повторно — второй подписки нет
        await Task.Delay(50, PresentationTest.Ct);
        Assert.Equal(1, supervisor.Count(Methods.ProcessWatch));

        supervisor.Notify(Methods.ProcessSnapshot, """{"sessionId":"s_1","at":"2026-12-26T09:35:10Z","processes":[{"pid":44128,"parentPid":51580,"name":"claude.exe","sessionId":"s_1","cpuMs":1250},{"pid":41976,"parentPid":44128,"name":"bash.exe","sessionId":"s_1"}],"ports":[]}""");
        await PresentationTest.UntilAsync(() => processes.Rows.Count == 2);
        Assert.Equal("12,5 %", processes.Rows[0].CpuText);
        Assert.Equal("2 процесса · 0 портов", processes.StatusText);
        Assert.Empty(processes.Ports);

        supervisor.Notify(Methods.ProcessSnapshot, """{"sessionId":"s_other","at":"2026-12-26T09:35:12Z","processes":[],"ports":[]}""");
        await Task.Delay(50, PresentationTest.Ct);
        Assert.Equal(2, processes.Rows.Count); // чужая сессия — игнор

        processes.Deactivate();
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.ProcessUnwatch) == 1);
        supervisor.Notify(Methods.ProcessSnapshot, """{"sessionId":"s_1","at":"2026-12-26T09:35:14Z","processes":[],"ports":[]}""");
        await Task.Delay(50, PresentationTest.Ct);
        Assert.Equal(2, processes.Rows.Count); // после деактивации снимки не применяются
    }

    [Fact]
    public async Task СмертьХарнеса_СменаId_ИНеWindows()
    {
        var notSupported = false;
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.ProcessList, request => notSupported
                ? FakeSupervisor.Fail(request, (int)RpcErrorCode.NotSupported, "not supported", """{"feature":"process:list"}""")
                : FakeSupervisor.Ok(request, List));
            s.On(Methods.PortsList, Ports);
            s.On(Methods.ProcessWatch, "{}");
            s.On(Methods.ProcessUnwatch, "{}");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var id = "s_1";
        var processes = new ProcessesViewModel(app.Client!, SynchronousDispatcher.Instance, () => id);
        processes.Activate();
        await PresentationTest.UntilAsync(() => processes.Rows.Count == 5);

        processes.Stop(); // processState exited
        Assert.Equal("Процесс харнеса умер", processes.StatusText);
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.ProcessUnwatch) == 1);
        Assert.Equal(5, processes.Rows.Count); // дерево остаётся

        id = "s_2"; // перезапуск — id сменился, панель активна: подписка заново
        processes.Activate();
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.ProcessWatch) == 2);
        processes.Rebind();
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.ProcessWatch) == 3);
        var watch = PresentationTest.Params(supervisor.Requests.Where(r => r.Method == Methods.ProcessWatch).Last(), ProtocolJson.Wire.ProcessWatchParams);
        Assert.Equal("s_2", watch.SessionId);

        notSupported = true;
        processes.Reset();
        processes.Deactivate();
        processes.Activate();
        await PresentationTest.UntilAsync(() => processes.StatusText == "Процессы недоступны на этой системе");
        Assert.Empty(processes.Rows);
    }
}
