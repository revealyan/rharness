using System.Collections.Concurrent;
using System.Threading.Channels;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>
/// Фиктивный супервизор на строках: читает кадры клиента из <see cref="InMemoryTransport"/>, отвечает по реестру
/// обработчиков (метод → готовый ответ; null — промолчать, ответ придёт потом через <see cref="Reply"/>),
/// метод без обработчика — -32601. <c>initialize</c> и <c>ping</c> (барьер) отвечают по умолчанию.
/// Всё, что пришло (включая ответы клиента на approval/request), — в <see cref="Requests"/>.
/// </summary>
internal sealed class FakeSupervisor : IAsyncDisposable
{
    private const string Handshake =
        """{"protocolVersion":"1","supervisorVersion":"0.1.0","encoding":"json","capabilities":["harnesses.install","accounts.login","env.detect","approval.interactive"]}""";

    private readonly Dictionary<string, Func<RpcMessage, RpcMessage?>> _handlers = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    public FakeSupervisor(Action<FakeSupervisor>? configure = null)
    {
        On(Methods.Initialize, request => RpcMessage.Success(request.Id!.Value, ClientTest.Element(Handshake)));
        On("ping", request => RpcMessage.Success(request.Id!.Value, RpcMessage.EmptyObject));
        configure?.Invoke(this);
        _loop = RunAsync();
    }

    public InMemoryTransport Transport { get; } = new();

    /// <summary>Все кадры клиента в порядке поступления: запросы и ответы на наши запросы.</summary>
    public ConcurrentQueue<RpcMessage> Requests { get; } = new();

    /// <summary>Обработчик метода: возвращает ответ или null — промолчать.</summary>
    public void On(string method, Func<RpcMessage, RpcMessage?> handler) => _handlers[method] = handler;

    /// <summary>Ответить на запрос позже — из теста, после паузы или уведомлений.</summary>
    public void Reply(RpcMessage request, RpcMessage response) => Transport.Send(RpcFraming.Encode(response));

    /// <summary>Уведомление от имени супервизора.</summary>
    public void Notify(string method, string paramsJson) => Transport.Send(ClientTest.Notify(method, paramsJson));

    /// <summary>Обрыв канала.</summary>
    public void Close(int? exitCode = 0, string? stderrTail = null) => Transport.Close(exitCode, stderrTail);

    /// <summary>Первый запрос клиента с этим методом.</summary>
    public RpcMessage Request(string method) => Requests.First(r => r.Method == method);

    private async Task RunAsync()
    {
        try
        {
            while (true)
            {
                var message = ClientTest.Decode(await Transport.ReceiveAsync(_stop.Token));
                Requests.Enqueue(message);
                if (message.Id is null || message.Method is null)
                {
                    continue; // ответ оболочки на наш запрос — только запомнили
                }

                if (!_handlers.TryGetValue(message.Method, out var handler))
                {
                    Transport.Send(RpcFraming.Encode(RpcMessage.Failure(message.Id, RpcError.MethodNotFound(message.Method))));
                }
                else if (handler(message) is { } response)
                {
                    Transport.Send(RpcFraming.Encode(response));
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ChannelClosedException)
        {
            // стоп или транспорт закрыт тестом
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        try
        {
            await _loop;
        }
        catch
        {
            // ожидаемо при отмене
        }

        Transport.Close();
    }
}
