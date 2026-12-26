using System.Security.Cryptography;
using System.Text;
using System.Buffers.Text;

namespace Rharness.Supervisor.Remote;

/// <summary>
/// Секрет доступа Remote control (раздел 15): 256 случайных бит в base64url без padding (43 символа — влезает в URL-фрагмент
/// и в QR). Сравнение — постоянное время по байтам, чтобы по задержке ответа нельзя было подобрать символ.
/// В логи токен не пишется — только <see cref="Mask"/>.
/// </summary>
public static class RemoteToken
{
    public const int ByteLength = 32;

    /// <summary>Алфавит base64url (RFC 4648 §5): буквы, цифры, <c>-</c>, <c>_</c>; без <c>=</c>.</summary>
    public const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

    public static string New() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(ByteLength));

    /// <summary>Токен из URL-фрагмента или handshake совпадает с текущим; null и чужая длина — false.</summary>
    public static bool Matches(string? presented, string expected)
    {
        if (presented is null || presented.Length != expected.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(presented), Encoding.ASCII.GetBytes(expected));
    }

    /// <summary>Для лога: виден только хвост, как у ключей (<c>…abcd</c>).</summary>
    public static string Mask(string token) => "…" + token[^4..];
}
