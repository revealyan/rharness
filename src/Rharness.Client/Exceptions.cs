using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Client;

/// <summary>
/// Ошибка, которую супервизор прислал в ответе (docs/protocol.md, раздел 6): код + data. <c>message</c> — английская
/// строка для логов; оболочка свой текст берёт по <see cref="Code"/>. -32001 превращается в
/// <see cref="ProtocolVersionMismatchException"/>; всё остальное пробрасывается как есть (в том числе -32014 NOT_SUPPORTED).
/// </summary>
public class RpcException : Exception
{
    internal RpcException(RpcError error) : base($"{error.Message} ({error.Code})")
    {
        Code = error.Code;
        Details = error.Data;
    }

    /// <summary>Число с провода; известные значения — <see cref="RpcErrorCode"/>.</summary>
    public int Code { get; }

    /// <summary>Поле <c>data</c> ошибки — JSON-объект с деталями (<c>{harness}</c>, <c>{sessionId}</c>…) или null.</summary>
    public JsonElement? Details { get; }

    /// <summary>Ответ супервизора с этим кодом?</summary>
    public bool Is(RpcErrorCode code) => Code == (int)code;

    /// <summary>Ошибка ответа → исключение клиента: несовпадение версии — особый случай, остальное — <see cref="RpcException"/>.</summary>
    internal static Exception From(RpcError error) =>
        error.Code == (int)RpcErrorCode.ProtocolVersionMismatch
            ? new ProtocolVersionMismatchException(error)
            : new RpcException(error);
}

/// <summary>-32001: супервизор говорит на другой версии протокола и после ответа закрывает канал (код выхода 3).</summary>
public sealed class ProtocolVersionMismatchException : RpcException
{
    internal ProtocolVersionMismatchException(RpcError error) : base(error) => Supported = ReadSupported(error.Data);

    /// <summary>Версии, которые супервизор поддерживает (<c>data.supported</c>).</summary>
    public IReadOnlyList<string> Supported { get; }

    /// <summary>Человекочитаемое пояснение — для баннера «обновите оболочку или супервизора».</summary>
    public override string Message =>
        $"Супервизор говорит на другой версии протокола: поддерживает {string.Join(", ", Supported)}, оболочка — {ProtocolInfo.Version}.";

    private static IReadOnlyList<string> ReadSupported(JsonElement? data)
    {
        if (data is not { ValueKind: JsonValueKind.Object } element
            || !element.TryGetProperty("supported", out var array)
            || array.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return array.EnumerateArray().Select(item => item.ToString()).ToArray();
    }
}

/// <summary>Канал закрылся, пока запрос ждал ответа (супервизор упал или его закрыли). Как именно — в <see cref="Closed"/>.</summary>
public sealed class ChannelClosedException : Exception
{
    internal ChannelClosedException(TransportClosed closed) : base(Describe(closed)) => Closed = closed;

    /// <summary>Код выхода и хвост stderr потомка на момент обрыва.</summary>
    public TransportClosed Closed { get; }

    private static string Describe(TransportClosed closed)
    {
        var code = closed.ExitCode?.ToString() ?? "?";
        return closed.StderrTail is { } tail
            ? $"Канал с супервизором закрыт (код выхода {code}). stderr: {tail}"
            : $"Канал с супервизором закрыт (код выхода {code}).";
    }
}

/// <summary><c>rharness-supervisor.exe</c> не найден ни по настройке, ни рядом с оболочкой — «переустановить».</summary>
public sealed class SupervisorNotFoundException : Exception
{
    internal SupervisorNotFoundException(IReadOnlyList<string> probed)
        : base("rharness-supervisor не найден. Искали: " + string.Join("; ", probed)) => Probed = probed;

    /// <summary>Пути, по которым искали.</summary>
    public IReadOnlyList<string> Probed { get; }
}
