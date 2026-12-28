using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Client;
using Rharness.Presentation.Session;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Общие помощники тестов Presentation: кадры от имени супервизора, разбор кадров, событие <c>session/event</c>,
/// «барьер» (запрос-ответ после уведомлений — с синхронным dispatcher всё отправленное раньше уже обработано;
/// вариант в обе стороны — <see cref="BarrierBothWaysAsync"/>), подключённое приложение на фиктивном супервизоре.
/// </summary>
internal static class PresentationTest
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>Токен отмены xunit v3 — на случай зависшего ожидания.</summary>
    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static RpcMessage Decode(string frame) => RpcFraming.Decode(frame)!;

    public static string Ok(long id, string resultJson) => $$"""{"jsonrpc":"2.0","id":{{id}},"result":{{resultJson}}}""";

    public static string Fail(long id, int code, string message, string? dataJson = null)
    {
        var data = dataJson is null ? string.Empty : $",\"data\":{dataJson}";
        return $$$"""{"jsonrpc":"2.0","id":{{{id}}},"error":{"code":{{{code}}},"message":"{{{message}}}"{{{data}}}}}""";
    }

    public static string Notify(string method, string paramsJson) =>
        $$"""{"jsonrpc":"2.0","method":"{{method}}","params":{{paramsJson}}}""";

    /// <summary>Params события <c>session/event</c>: <c>kind</c> первым (так требует union-читатель ProtocolJson), нагрузка плоско.</summary>
    public static string EventParams(string sessionId, long seq, string kind, string payloadJson = "{}")
    {
        var payload = payloadJson == "{}" ? string.Empty : "," + payloadJson[1..^1];
        return $$"""{"kind":"{{kind}}","sessionId":"{{sessionId}}","seq":{{seq}},"at":"2026-12-21T14:00:00.{{seq % 1000:d3}}Z"{{payload}}}""";
    }

    public static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement.Clone();

    public static T Params<T>(RpcMessage request, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, typeInfo)!;

    /// <summary>
    /// Ждёт, пока цикл чтения разберёт всё отправленное раньше: ping после уведомлений. Гарантия — только для
    /// направления «супервизор → клиент» (состояние view-model после событий). Кадры, которые клиент сам пишет
    /// супервизору из цикла чтения (подтверждение на <c>approval/request</c>), барьер не ждёт —
    /// см. <see cref="BarrierBothWaysAsync"/>.
    /// </summary>
    public static Task BarrierAsync(SupervisorClient client) =>
        client.Connection.RequestAsync("ping", RpcMessage.EmptyObject, Ct).WaitAsync(Timeout, Ct);

    /// <summary>
    /// Как <see cref="BarrierAsync"/>, плюс фиктивный супервизор уже прочитал всё, что клиент написал к этому
    /// моменту, — в том числе ответ цикла чтения на запрос супервизора (подтверждение «карточка показана» на
    /// <c>approval/request</c>). Одного ping здесь мало: ответ пишет цикл чтения клиента, он конкурирует с нашим
    /// ping за канал «клиент → супервизор», и к ответу на ping кадр может ещё не быть в <c>Requests</c>.
    /// Первый ping гарантирует, что цикл чтения обработал запрос — ответ уже записан в канал; второй уходит после
    /// него, а канал FIFO — значит к ответу на второй ping супервизор кадр записал. Нужен перед проверкой
    /// <c>Requests</c> на такой кадр; для состояния view-model хватает <see cref="BarrierAsync"/>.
    /// </summary>
    public static async Task BarrierBothWaysAsync(SupervisorClient client)
    {
        await BarrierAsync(client);
        await BarrierAsync(client);
    }

    /// <summary>Ждёт условие, которое выполняется в чужом продолжении (закрытие канала) — опросом, до Timeout.</summary>
    public static async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (true)
        {
            try
            {
                if (condition())
                {
                    return;
                }
            }
            catch (InvalidOperationException)
            {
                // коллекцию изменили в другом потоке (цикл чтения применяет ответы) — переспросим на следующем тике
            }

            Assert.True(DateTime.UtcNow < deadline, "Условие не выполнено за " + Timeout);
            await Task.Delay(10, Ct);
        }
    }

    /// <summary>Приложение, подключённое к фиктивному супервизору.</summary>
    public static async Task<AppViewModel> ConnectAsync(FakeSupervisor supervisor, IUiDispatcher? dispatcher = null)
    {
        var app = new AppViewModel(new FakeSupervisorFactory(supervisor), dispatcher ?? SynchronousDispatcher.Instance);
        await app.ConnectAsync(Ct);
        Assert.Equal(ConnectionState.Connected, app.ConnectionState);
        return app;
    }

    /// <summary>Черновик с заполненными чипами — то, что человек собрал бы руками.</summary>
    public static SessionViewModel Draft(ShellViewModel shell, string projectPath = @"C:\work\app")
    {
        var draft = shell.NewSession();
        draft.Composer.Project.Value = projectPath;
        return draft;
    }
}
