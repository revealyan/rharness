using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>Рамка канала: одна JSON-строка — одно сообщение, конец \n, без \r; пустые строки игнорируются.</summary>
public class RpcFramingTests
{
    private const string Request = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""";

    private const string Notification = """{"jsonrpc":"2.0","method":"session/event","params":{"kind":"turnEnd","sessionId":"s_7f3a","seq":23,"at":"2026-12-21T14:00:40.200Z","durationMs":32000,"stopReason":"endTurn"}}""";

    [Fact]
    public void Кадр_ЗаканчиваетсяПереводомСтроки_БезCr()
    {
        var frame = RpcFraming.Encode(RpcMessage.Request(1, Methods.Initialize, RpcMessage.EmptyObject));
        Assert.EndsWith("\n", frame);
        Assert.DoesNotContain("\r", frame);
        Assert.Equal(1, CountLineFeeds(frame));
    }

    [Fact]
    public void Кадр_ПереводыСтрокиВнутриСтрокЭкранированы()
    {
        var frame = RpcFraming.Encode(RpcMessage.Request(1, Methods.SessionSendMessage, JsonSerializer.SerializeToElement(new SessionSendMessageParams("s_7f3a", "первая\nвторая\r\nтретья"), ProtocolJson.Wire.SessionSendMessageParams)));
        Assert.Equal(1, CountLineFeeds(frame));
        Assert.Contains("""первая\nвторая\r\nтретья""", frame);
    }

    [Fact]
    public void Строка_ВСообщение_ИОбратно()
    {
        var message = RpcFraming.Decode(Request)!;
        Assert.Equal("2.0", message.Jsonrpc);
        Assert.Equal(1, message.Id);
        Assert.Equal(Methods.Initialize, message.Method);
        Assert.Equal("""{}""", message.Params!.Value.GetRawText());
        Assert.Equal(Request + "\n", RpcFraming.Encode(message));
    }

    [Fact]
    public void ПустаяСтрока_Игнорируется()
    {
        Assert.Null(RpcFraming.Decode(""));
        Assert.Null(RpcFraming.Decode("   "));
        Assert.Null(RpcFraming.Decode("\r\n"));
        Assert.Null(RpcFraming.Decode(null));
    }

    [Fact]
    public void БитаяСтрока_ИсключениеДляОтвета32700()
    {
        Assert.ThrowsAny<JsonException>(() => RpcFraming.Decode("""{"jsonrpc":"2.0","id":3"""));
        Assert.ThrowsAny<JsonException>(() => RpcFraming.Decode("не json"));
    }

    [Fact]
    public void МассивВместоОбъекта_ИсключениеДляОтвета32600()
    {
        Assert.Throws<InvalidOperationException>(() => RpcFraming.Decode("[1,2]"));
        Assert.Throws<InvalidOperationException>(() => RpcFraming.Decode("null"));
    }

    [Fact]
    public void ДваСообщенияВБуфере_ДваСообщения()
    {
        var messages = RpcFraming.DecodeAll(Request + "\n" + Notification + "\n");
        Assert.Equal(2, messages.Count);
        Assert.Equal(Methods.Initialize, messages[0].Method);
        Assert.Equal(Methods.SessionEvent, messages[1].Method);
        Assert.Null(messages[1].Id);
    }

    [Fact]
    public void Буфер_CrlfПустыеСтрокиИХвостБезПереводаСтроки()
    {
        var messages = RpcFraming.DecodeAll("\r\n" + Request + "\r\n\n" + Notification);
        Assert.Equal(2, messages.Count);
        Assert.Equal(Request + "\n", RpcFraming.Encode(messages[0]));
    }

    private static int CountLineFeeds(string text) => text.Count(c => c == '\n');
}
