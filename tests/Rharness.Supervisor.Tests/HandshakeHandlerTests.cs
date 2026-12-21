namespace Rharness.Supervisor.Tests;

/// <summary>Обработчик гоняется на строках — без процессов и stdio.</summary>
public class HandshakeHandlerTests
{
    private const string InitializeResponse =
        """{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":"1","supervisorVersion":"0.1.0","capabilities":{}}}""";

    [Fact]
    public void Handle_ОбрабатываетСтрокиКанала()
    {
        var handler = new HandshakeHandler();

        // initialize → результат handshake, id эхом
        Assert.Equal(
            InitializeResponse,
            handler.Handle("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}"""));

        // id-строка тоже возвращается как есть
        Assert.Equal(
            """{"jsonrpc":"2.0","id":"abc","result":{"protocolVersion":"1","supervisorVersion":"0.1.0","capabilities":{}}}""",
            handler.Handle("""{"jsonrpc":"2.0","id":"abc","method":"initialize"}"""));

        // неизвестный метод → -32601
        Assert.Equal(
            """{"jsonrpc":"2.0","id":2,"error":{"code":-32601,"message":"Method not found"}}""",
            handler.Handle("""{"jsonrpc":"2.0","id":2,"method":"session/start"}"""));

        // неверный JSON → -32700, id неизвестен → null
        Assert.Equal(
            """{"jsonrpc":"2.0","id":null,"error":{"code":-32700,"message":"Parse error"}}""",
            handler.Handle("""{"jsonrpc":"2.0","id":3"""));

        // корректный JSON, но не объект → -32600
        Assert.Equal(
            """{"jsonrpc":"2.0","id":null,"error":{"code":-32600,"message":"Invalid Request"}}""",
            handler.Handle("[1,2]"));

        // пустая строка → без ответа
        Assert.Null(handler.Handle(""));
        Assert.Null(handler.Handle("   "));
    }
}
