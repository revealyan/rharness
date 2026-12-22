using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>Конверт JSON-RPC 2.0: четыре вида объекта в одном record, фабрики ошибок.</summary>
public class RpcMessageTests
{
    private static JsonTypeInfo<RpcMessage> TypeInfo => ProtocolJson.Wire.RpcMessage;

    [Fact]
    public void Запрос_КруговойПроход() =>
        Json.RoundtripIsEquivalent(
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"1","clientInfo":{"name":"rharness","version":"0.1.0"}}}""",
            TypeInfo);

    [Fact]
    public void Уведомление_БезId_КруговойПроход()
    {
        var json = Json.Roundtrip("""{"jsonrpc":"2.0","method":"session/event","params":{"kind":"textDelta","sessionId":"s_7f3a","seq":12,"at":"2026-12-21T14:00:00.123Z","text":"Привет, "}}""", TypeInfo);
        Assert.DoesNotContain("\"id\"", json);
        Assert.DoesNotContain("\"result\"", json);
        Assert.DoesNotContain("\"error\"", json);
    }

    [Fact]
    public void Результат_КруговойПроход() =>
        Json.RoundtripIsEquivalent("""{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":"1","supervisorVersion":"0.1.0","encoding":"json","capabilities":["harnesses.install","accounts.login","env.detect","approval.interactive"]}}""", TypeInfo);

    [Fact]
    public void РезультатNull_ПодтверждениеАпрува()
    {
        // пишется явный JSON null — подтверждение «карточка показана» на approval/request (раздел 5)
        Json.AssertEquivalent("""{"jsonrpc":"2.0","id":101,"result":null}""", JsonSerializer.Serialize(RpcMessage.Success(101, RpcMessage.NullValue), TypeInfo));

        // читается как null: получатель не различает result:null и отсутствие поля (содержание и не читается)
        var message = JsonSerializer.Deserialize("""{"jsonrpc":"2.0","id":101,"result":null}""", TypeInfo)!;
        Assert.Null(message.Result);
        Assert.Equal(101, message.Id);
    }

    [Fact]
    public void Ошибка_КруговойПроход() =>
        Json.RoundtripIsEquivalent("""{"jsonrpc":"2.0","id":7,"error":{"code":-32003,"message":"harness not installed","data":{"harness":"codex"}}}""", TypeInfo);

    [Fact]
    public void НеизвестныеПоляИгнорируются()
    {
        var message = JsonSerializer.Deserialize("""{"jsonrpc":"2.0","id":1,"method":"initialize","extra":true}""", TypeInfo)!;
        Assert.Equal("initialize", message.Method);
        Assert.Equal(1, message.Id);
    }

    [Fact]
    public void СтроковыйId_ВнеСпецификации_НеЧитается() =>
        // id — целое число (раздел 1); строка — нарушение контракта, получатель отвечает -32700 через исключение
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("""{"jsonrpc":"2.0","id":"abc","method":"initialize"}""", TypeInfo));

    [Fact]
    public void Фабрики_СобираютЧетыреВидаОбъекта()
    {
        var parms = JsonSerializer.SerializeToElement(new InitializeParams("1", new ClientInfo("rharness", "0.1.0")), ProtocolJson.Wire.InitializeParams);

        var request = RpcMessage.Request(4, Methods.ApprovalRespond, parms);
        Assert.Equal("2.0", request.Jsonrpc);
        Assert.Equal(4, request.Id);
        Assert.Equal(Methods.ApprovalRespond, request.Method);

        var notification = RpcMessage.Notification(Methods.SessionEvent);
        Assert.Null(notification.Id);

        Assert.Equal(4, RpcMessage.Success(4, RpcMessage.EmptyObject).Id);
        Assert.Null(RpcMessage.Failure(null, RpcError.ParseError()).Id);
        Assert.Equal(JsonValueKind.Object, RpcMessage.EmptyObject.ValueKind);
        Assert.Equal(JsonValueKind.Null, RpcMessage.NullValue.ValueKind);
    }

    [Fact]
    public void ФабрикиОшибок_КодыИData()
    {
        Assert.Equal(-32700, RpcError.ParseError().Code);
        Assert.Null(RpcError.ParseError().Data);
        Assert.Equal(-32600, RpcError.InvalidRequest().Code);

        var notFound = RpcError.MethodNotFound("session/start");
        Assert.Equal((int)RpcErrorCode.MethodNotFound, notFound.Code);
        Assert.Equal("""{"method":"session/start"}""", notFound.Data!.Value.GetRawText());
        Assert.Null(RpcError.MethodNotFound(null).Data);

        // на проводе — как в разделе 6
        Json.AssertEquivalent(
            """{"jsonrpc":"2.0","id":2,"error":{"code":-32601,"message":"Method not found","data":{"method":"session/start"}}}""",
            JsonSerializer.Serialize(RpcMessage.Failure(2, notFound), TypeInfo));
    }

    [Fact]
    public void КодыОшибок_ИзРаздела6()
    {
        Assert.Equal(-32700, (int)RpcErrorCode.ParseError);
        Assert.Equal(-32600, (int)RpcErrorCode.InvalidRequest);
        Assert.Equal(-32601, (int)RpcErrorCode.MethodNotFound);
        Assert.Equal(-32602, (int)RpcErrorCode.InvalidParams);
        Assert.Equal(-32603, (int)RpcErrorCode.InternalServerError);
        Assert.Equal(-32000, (int)RpcErrorCode.NotInitialized);
        Assert.Equal(-32016, (int)RpcErrorCode.ProcessDied);
    }
}
