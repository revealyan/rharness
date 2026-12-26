using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>Общие помощники тестов хоста: прогон на строках (без процессов), поиск ответа по id, результат → DTO.</summary>
internal static class HostTest
{
    public const string Initialize =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"1","clientInfo":{"name":"rharness","version":"0.1.0"}}}""";

    /// <summary>Роутер по умолчанию: реестр со всеми методами сборки 1 на фейках (ResourcesTestSetup: ничего не установлено, сессий нет).</summary>
    public static MethodRouter CreateRouter(Action<ClientInfo?>? onInitialized = null) =>
        new ResourcesTestSetup().CreateRouter(onInitialized);

    /// <summary>Прогоняет вход до конца stdin на StringReader/StringWriter; возвращает код выхода и ответы по порядку.
    /// <paramref name="shutdown"/> — общий сигнал выхода хоста и lifecycle реестра (R0.8c).</summary>
    public static async Task<(int ExitCode, List<RpcMessage> Responses)> RunAsync(string input, MethodRouter? router = null, ShutdownSignal? shutdown = null)
    {
        var output = new StringWriter();
        var writer = new RpcWriter(output);
        var host = new RpcHost(new StringReader(input), writer, router ?? CreateRouter(), new OutboundCalls(writer), null, shutdown);
        var code = await host.RunAsync();
        return (code, RpcFraming.DecodeAll(output.ToString()).ToList());
    }

    public static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement.Clone();

    public static RpcMessage Decode(string json) => RpcFraming.Decode(json)!;

    /// <summary>Запрос метода с params из JSON (по умолчанию <c>{}</c>) — как его послала бы оболочка.</summary>
    public static Task<RpcMessage?> CallAsync(this MethodRouter router, long id, string method, string parms = "{}") =>
        router.HandleAsync(RpcMessage.Request(id, method, Element(parms)), TestContext.Current.CancellationToken);

    public static RpcMessage Find(this List<RpcMessage> responses, long id) => responses.Single(r => r.Id == id);

    public static T Result<T>(this RpcMessage response, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(response.Result!.Value, typeInfo)!;

    /// <summary>params уведомления/запроса супервизора (исходящие вызовы в тестах канала).</summary>
    public static T Params<T>(this RpcMessage notification, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(notification.Params!.Value, typeInfo)!;
}
