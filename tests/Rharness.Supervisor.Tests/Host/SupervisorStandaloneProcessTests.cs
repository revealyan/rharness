using System.Diagnostics;
using System.Text;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// Реальный rharness-supervisor.exe в режиме standalone (R0.5b): <c>--standalone --pipe &lt;имя&gt; --idle-timeout 0.2 --root &lt;temp&gt;</c>.
/// Подключиться по паре пайпов → <c>supervisor/status</c> (<c>mode = standalone</c>, pid = процессу) → отключиться → процесс жив →
/// второй экземпляр с тем же именем выходит с кодом 0 сразу (не трогая первый) → переподключиться к тому же pid → отключиться →
/// простой → код 0.
/// </summary>
public class SupervisorStandaloneProcessTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    // exe копируется в выходную папку тестов вместе со ссылкой на проект Supervisor
    private static string ExePath => Path.Combine(AppContext.BaseDirectory, "rharness-supervisor.exe");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ПодключитьСтатусОтключить_ВторойЭкземплярКод0_ПереподключитьТотЖеPid_ПростойКод0()
    {
        var name = "rharness-tests-" + Guid.NewGuid().ToString("N");
        var root = Path.Combine(Path.GetTempPath(), "rharness-tests-" + Guid.NewGuid().ToString("N"));
        using var process = Start(name, root);
        using (var client = await PipeTestClient.ConnectAsync(name, Timeout, Ct))
        {
            var hello = await client.InitializeAsync();
            Assert.Equal(ProtocolInfo.Version, hello.Result(ProtocolJson.Wire.InitializeResult).ProtocolVersion);
            var status = (await client.CallAsync(2, Methods.SupervisorStatus)).Result(ProtocolJson.Wire.SupervisorStatusResult);
            Assert.Equal((SupervisorMode.Standalone, process.Id, SupervisorInfo.Version), (status.Mode, status.Pid, status.Version));
            Assert.StartsWith(root, status.DataDir);
        }

        await Task.Delay(300, Ct); // EOF на .in — супервизор видит отключение и слушает заново
        Assert.False(process.HasExited); // окно «закрыли» — супервизор жив

        using (var second = Start(name, root))
        {
            await second.WaitForExitAsync(Ct).WaitAsync(Timeout, Ct); // пайпы заняты — сразу код 0, базу не трогает
            Assert.Equal(RpcHost.ExitCodeEof, second.ExitCode);
        }

        Assert.False(process.HasExited);
        using (var again = await PipeTestClient.ConnectAsync(name, Timeout, Ct))
        {
            Assert.Equal(ProtocolInfo.Version, (await again.InitializeAsync()).Result(ProtocolJson.Wire.InitializeResult).ProtocolVersion); // рукопожатие новое
            var status = (await again.CallAsync(2, Methods.SupervisorStatus)).Result(ProtocolJson.Wire.SupervisorStatusResult);
            Assert.Equal(process.Id, status.Pid); // тот же процесс — сессии и база на месте
        }

        await process.WaitForExitAsync(Ct).WaitAsync(Timeout, Ct); // 0.2 мин = 12 с простоя без клиентов и сессий
        Assert.Equal(RpcHost.ExitCodeEof, process.ExitCode);
    }

    private static Process Start(string pipeName, string root)
    {
        Assert.True(File.Exists(ExePath), $"нет {ExePath} — собери rharness-supervisor");
        var startInfo = new ProcessStartInfo(ExePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in new[] { "--standalone", "--pipe", pipeName, "--idle-timeout", "0.2", "--root", root })
        {
            startInfo.ArgumentList.Add(argument);
        }

        var process = Process.Start(startInfo)!;
        _ = process.StandardError.ReadToEndAsync(); // stderr — лог: не копим в трубе
        return process;
    }
}
