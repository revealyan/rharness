using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Состояние handshake (docs/protocol.md, раздел 2): до <c>initialize</c> всё, кроме него, — NOT_INITIALIZED;
/// несовпадение версии — терминально, после ответа канал закрывается (код выхода 3).
/// </summary>
public enum HandshakeState
{
    NotInitialized,
    Initialized,
    VersionMismatch,
}

/// <summary>
/// Диспетчер входящих сообщений оболочки (разделы 1–2, 6). <c>initialize</c> — машина состояний самого роутера
/// (повторный вызов идемпотентен: тот же ответ); остальные методы — реестр <c>Methods.*</c> → обработчик:
/// <c>params</c> → типизированный DTO через <see cref="ProtocolJson"/>, результат → <c>result</c>.
/// Ошибки: неизвестный метод → -32601; до initialize → -32000; <see cref="RpcException"/> из обработчика → его код;
/// <see cref="JsonException"/> в params → -32602; прочее → -32603. Уведомление (без id) никогда не получает ответа.
/// </summary>
public sealed class MethodRouter
{
    /// <summary>Низкоуровневый обработчик: весь конверт на входе, готовый ответ (null — не отвечать) на выходе.</summary>
    public delegate Task<RpcMessage?> Handler(RpcMessage request, CancellationToken ct);

    private readonly Dictionary<string, Handler> _handlers = new(StringComparer.Ordinal);
    private readonly InitializeResult _handshake;
    private readonly Action<ClientInfo?>? _onInitialized;

    /// <param name="handshake">Ответ <c>initialize</c> — один и тот же на всё время жизни канала.</param>
    /// <param name="onInitialized"><c>clientInfo</c> оболочки — только для лога.</param>
    public MethodRouter(InitializeResult handshake, Action<ClientInfo?>? onInitialized = null)
    {
        _handshake = handshake;
        _onInitialized = onInitialized;
    }

    public HandshakeState State { get; private set; }

    public bool IsInitialized => State == HandshakeState.Initialized;

    public void Register(string method, Handler handler)
    {
        if (!_handlers.TryAdd(method, handler))
        {
            throw new InvalidOperationException($"Метод '{method}' уже зарегистрирован.");
        }
    }

    /// <summary>Типизированная регистрация: <c>params</c> → <typeparamref name="TParams"/>, <typeparamref name="TResult"/> → <c>result</c>.</summary>
    public void Register<TParams, TResult>(string method, Func<TParams, CancellationToken, Task<TResult>> handler)
    {
        var parmsType = TypeOf<TParams>(method);
        var resultType = TypeOf<TResult>(method);
        Register(method, async (request, ct) =>
        {
            var parms = ReadParams(request, parmsType);
            var result = await handler(parms, ct).ConfigureAwait(false);
            // для уведомления (id нет) ответ будет отброшен в HandleAsync — id не важен
            return RpcMessage.Success(request.Id.GetValueOrDefault(), JsonSerializer.SerializeToElement(result, resultType));
        });
    }

    /// <summary>Синхронный вариант типизированной регистрации.</summary>
    public void Register<TParams, TResult>(string method, Func<TParams, TResult> handler) =>
        Register<TParams, TResult>(method, (parms, _) => Task.FromResult(handler(parms)));

    /// <summary>Заглушка метода до его задачи: -32014 NOT_SUPPORTED с <c>data: {"feature": метод}</c>.</summary>
    public void RegisterNotSupported(string method) =>
        Register(method, (_, _) => Task.FromException<RpcMessage?>(new RpcException(HostErrors.NotSupported(method))));

    public async Task<RpcMessage?> HandleAsync(RpcMessage request, CancellationToken ct)
    {
        // «нет jsonrpc» / «нет method» — битый конверт: -32600 даже без id, это не уведомление
        if (request.Jsonrpc != RpcMessage.Version || request.Method is null)
        {
            return RpcMessage.Failure(request.Id, RpcError.InvalidRequest());
        }

        if (request.Method == Methods.Initialize)
        {
            return Initialize(request);
        }

        if (!_handlers.TryGetValue(request.Method, out var handler))
        {
            return Respond(request.Id, RpcError.MethodNotFound(request.Method));
        }

        if (!IsInitialized)
        {
            return Respond(request.Id, HostErrors.NotInitialized());
        }

        try
        {
            var response = await handler(request, ct).ConfigureAwait(false);
            return request.Id is null ? null : response;
        }
        catch (RpcException e)
        {
            return Respond(request.Id, e.Error);
        }
        catch (JsonException e)
        {
            return Respond(request.Id, HostErrors.InvalidParams(Field(e.Path), e.Message));
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return Respond(request.Id, HostErrors.InternalError(e.Message));
        }
    }

    private RpcMessage? Initialize(RpcMessage request)
    {
        if (request.Id is not { } id)
        {
            return null;
        }

        try
        {
            var parms = ReadParams(request, ProtocolJson.Wire.InitializeParams);
            if (parms.ProtocolVersion is null)
            {
                throw new RpcException(HostErrors.InvalidParams("protocolVersion", "missing"));
            }

            if (parms.ProtocolVersion != ProtocolInfo.Version)
            {
                State = HandshakeState.VersionMismatch;
                return RpcMessage.Failure(id, HostErrors.ProtocolVersionMismatch());
            }

            State = HandshakeState.Initialized;
            _onInitialized?.Invoke(parms.ClientInfo);
            return RpcMessage.Success(id, JsonSerializer.SerializeToElement(_handshake, ProtocolJson.Wire.InitializeResult));
        }
        catch (RpcException e)
        {
            return RpcMessage.Failure(id, e.Error);
        }
        catch (JsonException e)
        {
            return RpcMessage.Failure(id, HostErrors.InvalidParams(Field(e.Path), e.Message));
        }
    }

    /// <summary><c>params</c> → <typeparamref name="TParams"/>; отсутствующие params читаются как <c>{}</c> — так пустые параметры и кодируются.</summary>
    private static TParams ReadParams<TParams>(RpcMessage request, JsonTypeInfo<TParams> typeInfo) =>
        JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, typeInfo)!;

    private static JsonTypeInfo<T> TypeOf<T>(string method) =>
        ProtocolJson.Wire.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
            ?? throw new InvalidOperationException($"Тип {typeof(T).Name} (метод '{method}') не зарегистрирован в ProtocolJson.");

    private static string? Field(string? path) => path is null or "$" ? null : path.TrimStart('$', '.');

    private static RpcMessage? Respond(long? id, RpcError error) => id is null ? null : RpcMessage.Failure(id, error);
}
