using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>
/// Реальный rharness-supervisor.exe как потомок (StdioChildTransport + SupervisorClient): handshake, каталог, неизвестный метод,
/// закрытие с кодом 0; -32001 → код 3. exe лежит рядом с тестами — его копирует ссылка на проект Supervisor.
/// </summary>
public class SupervisorProcessTests
{
    private static SupervisorLocator Adjacent { get; } = new(baseDirectory: AppContext.BaseDirectory);

    /// <summary>Супервизор — с временным каталогом данных: тест не зависит от настоящей базы машины (и её версии схемы).</summary>
    private static SupervisorClient SpawnIsolated(ClientInfo? clientInfo = null) =>
        SupervisorClient.Spawn(Adjacent, clientInfo, arguments: ["--root", Path.Combine(Path.GetTempPath(), "rharness-tests-" + Guid.NewGuid().ToString("N"))]);

    [Fact]
    public async Task РеальныйСупервизор_InitializeКаталогНеизвестныйМетодЗакрыть_Код0()
    {
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, SupervisorLocator.FileName)), "собери rharness-supervisor");
        var client = SpawnIsolated();
        await using (client)
        {
            var hello = await client.ConnectAsync(ClientTest.Ct);
            Assert.Equal(ProtocolInfo.Version, hello.ProtocolVersion);
            Assert.Equal("json", hello.Encoding);
            Assert.Contains("harnesses.install", hello.Capabilities);
            Assert.Contains("approval.interactive", hello.Capabilities);

            // каталог читается типизированно; наполнение — задача 5 (роутер main пока отвечает пустым списком)
            var catalog = await client.Harnesses.CatalogAsync(ClientTest.Ct);
            Assert.NotNull(catalog);
            Assert.All(catalog.Harnesses, harness => Assert.False(string.IsNullOrEmpty(harness.Name)));

            var error = await Assert.ThrowsAsync<RpcException>(
                () => client.Connection.RequestAsync("foo/bar", RpcMessage.EmptyObject, ClientTest.Ct));
            Assert.True(error.Is(RpcErrorCode.MethodNotFound));
            Assert.Equal("foo/bar", error.Details!.Value.GetProperty("method").GetString());
        }

        var closed = await client.Closed.WaitAsync(ClientTest.Timeout, ClientTest.Ct);
        Assert.Equal(0, closed.ExitCode); // EOF на stdin → корректный выход (раздел 1)
        Assert.Contains("initialize от rharness 0.1.0", closed.StderrTail); // stderr — лог, хвост собран
    }

    [Fact]
    public async Task НесовпадениеВерсии_СупервизорЗакрываетсяСКодом3()
    {
        var client = SpawnIsolated();
        await using (client)
        {
            client.Connection.Start();
            var parms = ClientTest.Element("""{"protocolVersion":"2","clientInfo":{"name":"rharness","version":"0.1.0"}}""");

            var error = await Assert.ThrowsAsync<ProtocolVersionMismatchException>(
                () => client.Connection.RequestAsync(Methods.Initialize, parms, ClientTest.Ct));

            Assert.Equal([ProtocolInfo.Version], error.Supported);
            var closed = await client.Closed.WaitAsync(ClientTest.Timeout, ClientTest.Ct);
            Assert.Equal(3, closed.ExitCode);
        }
    }
}
