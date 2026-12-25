using System.Text.Json;

namespace Rharness.Protocol;

/// <summary>
/// Рамка канала (docs/protocol.md, раздел 1): одна JSON-строка — одно сообщение, конец <c>\n</c>, без <c>\r</c>.
/// Строки в канал пишутся в UTF-8 без BOM — это забота потока (<c>new UTF8Encoding(false)</c>), здесь только текст.
/// </summary>
public static class RpcFraming
{
    /// <summary>Конец кадра.</summary>
    public const string LineFeed = "\n";

    /// <summary>Сообщение → кадр: JSON одной строкой + <c>\n</c>. Переводы строк внутри строк JSON экранированы, сырых <c>\r</c> и <c>\n</c> нет.</summary>
    public static string Encode(RpcMessage message) =>
        JsonSerializer.Serialize(message, ProtocolJson.Wire.RpcMessage) + LineFeed;

    /// <summary>
    /// Кадр → сообщение. Пустая или из одних пробелов строка → null (игнорируется по спецификации).
    /// ? решение дочки: не JSON → <see cref="JsonException"/> (отвечать -32700), JSON не объект →
    /// <see cref="InvalidOperationException"/> (отвечать -32600): два готовых исключения BCL вместо своего типа,
    /// хост ловит их и строит ответ фабриками <see cref="RpcError"/>. Проверки «нет jsonrpc» / «нет method» — дело диспетчера.
    /// Конечный <c>\r</c> снимается — толерантность к CRLF-партнёру.
    /// </summary>
    public static RpcMessage? Decode(string? line)
    {
        if (line is null)
        {
            return null;
        }

        var trimmed = line.TrimEnd();
        if (trimmed.Length == 0)
        {
            return null;
        }

        using var document = JsonDocument.Parse(trimmed);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("Кадр канала — не JSON-объект.");
        }

        return JsonSerializer.Deserialize(document.RootElement, ProtocolJson.Wire.RpcMessage)!;
    }

    /// <summary>Буфер с несколькими кадрами → сообщения по порядку; пустые строки пропускаются, хвост без <c>\n</c> считается последним кадром (как ReadLine на EOF).</summary>
    public static IReadOnlyList<RpcMessage> DecodeAll(string buffer)
    {
        var messages = new List<RpcMessage>();
        foreach (var line in buffer.Split('\n'))
        {
            if (Decode(line) is { } message)
            {
                messages.Add(message);
            }
        }

        return messages;
    }
}
