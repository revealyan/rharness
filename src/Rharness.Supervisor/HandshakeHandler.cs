using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rharness.Supervisor;

/// <summary>
/// Обработка одной строки канала (JSON-RPC 2.0, АДР-003) — только handshake <c>initialize</c>.
/// Роутер методов, уведомления и остальные ошибки — задача 2 (docs/ROADMAP.md).
/// </summary>
public sealed class HandshakeHandler
{
    private const string InitializeMethod = "initialize";

    private const int ParseErrorCode = -32700;
    private const int InvalidRequestCode = -32600;
    private const int MethodNotFoundCode = -32601;

    /// <summary>Ответ строкой JSON или null, если строка пустая и отвечать не на что.</summary>
    public string? Handle(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        RpcRequest request;
        try
        {
            using var document = JsonDocument.Parse(line);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Error(null, InvalidRequestCode, "Invalid Request");
            }

            request = JsonSerializer.Deserialize(document.RootElement, RpcJson.Default.RpcRequest)!;
        }
        catch (JsonException)
        {
            return Error(null, ParseErrorCode, "Parse error");
        }

        if (request.Method is null)
        {
            return Error(request.Id, InvalidRequestCode, "Invalid Request");
        }

        return request.Method == InitializeMethod
            ? Success(request.Id)
            : Error(request.Id, MethodNotFoundCode, "Method not found");
    }

    private static string Success(JsonElement? id) => JsonSerializer.Serialize(
        new RpcResponse { Id = id, Result = new InitializeResult() },
        RpcJson.Default.RpcResponse);

    private static string Error(JsonElement? id, int code, string message) => JsonSerializer.Serialize(
        new RpcResponse { Id = id, Error = new RpcError { Code = code, Message = message } },
        RpcJson.Default.RpcResponse);
}

// --- Формы сообщений для source-gen JSON. id хранится как JsonElement: в JSON-RPC это число, строка или null,
// --- и мы возвращаем его в ответ как есть. ---

internal sealed class RpcRequest
{
    public JsonElement? Id { get; set; }

    public string? Method { get; set; }
}

internal sealed class RpcResponse
{
    public string Jsonrpc { get; } = "2.0";

    public JsonElement? Id { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InitializeResult? Result { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RpcError? Error { get; init; }
}

internal sealed class InitializeResult
{
    public string ProtocolVersion { get; } = "1";

    public string SupervisorVersion { get; } = "0.1.0";

    public Capabilities Capabilities { get; } = new();
}

/// <summary>Пустой объект <c>{}</c>: capabilities супервизора появляются в задаче 2.</summary>
internal sealed class Capabilities
{
}

internal sealed class RpcError
{
    public required int Code { get; init; }

    public required string Message { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(RpcRequest))]
[JsonSerializable(typeof(RpcResponse))]
internal sealed partial class RpcJson : JsonSerializerContext;
