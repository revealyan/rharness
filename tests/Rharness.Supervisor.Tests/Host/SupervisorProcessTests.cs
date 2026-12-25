using System.Diagnostics;
using System.Text;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>Реальный rharness-supervisor.exe процессом: handshake по stdio, неизвестный метод, конец stdin → код 0; -32001 → код 3.</summary>
public class SupervisorProcessTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    // exe копируется в выходную папку тестов вместе со ссылкой на проект Supervisor
    private static string ExePath => Path.Combine(AppContext.BaseDirectory, "rharness-supervisor.exe");

    [Fact]
    public async Task РукопожатиеНеизвестныйМетодКонецStdin_Код0()
    {
        using var process = Start();

        await SendAsync(process, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"1"}}""");
        var hello = HostTest.Decode(await ReadLineAsync(process));
        Assert.Equal(1, hello.Id);
        Assert.Equal(ProtocolInfo.Version, hello.Result(ProtocolJson.Wire.InitializeResult).ProtocolVersion);
        Assert.Equal(SupervisorInfo.Capabilities, hello.Result(ProtocolJson.Wire.InitializeResult).Capabilities);

        await SendAsync(process, """{"jsonrpc":"2.0","id":2,"method":"foo/bar"}""");
        var error = HostTest.Decode(await ReadLineAsync(process));
        Assert.Equal(2, error.Id);
        Assert.Equal((int)RpcErrorCode.MethodNotFound, error.Error!.Code);

        process.StandardInput.Close();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.Equal(RpcHost.ExitCodeEof, process.ExitCode);
    }

    [Fact]
    public async Task НесовпадениеВерсии_Код3()
    {
        using var process = Start();

        await SendAsync(process, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2"}}""");
        var error = HostTest.Decode(await ReadLineAsync(process));
        Assert.Equal((int)RpcErrorCode.ProtocolVersionMismatch, error.Error!.Code);

        process.StandardInput.Close();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.Equal(RpcHost.ExitCodeProtocolMismatch, process.ExitCode);
    }

    /// <summary>Супервизор — с временным каталогом данных: тест не зависит от настоящей базы машины (и её версии схемы).</summary>
    private static Process Start()
    {
        Assert.True(File.Exists(ExePath), $"нет {ExePath} — собери rharness-supervisor");
        var startInfo = new ProcessStartInfo(ExePath)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        startInfo.ArgumentList.Add("--root");
        startInfo.ArgumentList.Add(Path.Combine(Path.GetTempPath(), "rharness-tests-" + Guid.NewGuid().ToString("N")));
        var process = Process.Start(startInfo)!;
        process.StandardInput.NewLine = "\n";
        _ = process.StandardError.ReadToEndAsync(); // stderr — лог: не копим в трубе
        return process;
    }

    private static Task SendAsync(Process process, string json) => process.StandardInput.WriteLineAsync(json);

    private static async Task<string> ReadLineAsync(Process process) =>
        await process.StandardOutput.ReadLineAsync().WaitAsync(Timeout) ?? throw new IOException("supervisor закрыл stdout");
}
