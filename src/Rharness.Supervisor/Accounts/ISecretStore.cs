using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Секреты именованных аккаунтов (ключи провайдеров) — по id аккаунта. Наружу ключ выходит только в момент
/// материализации (env спеки запуска) и проверки (заголовок HTTP); в метаданных, канале и UI его нет.
/// Настоящий — <see cref="DpapiSecretStore"/>; в тестах — память.
/// </summary>
public interface ISecretStore
{
    /// <summary>Ключ аккаунта или null — нет (не задан, удалён, не расшифровался: другой пользователь или компьютер).</summary>
    string? Get(string accountId);

    /// <summary>Ключ на месте — без расшифровки.</summary>
    bool Exists(string accountId);

    void Set(string accountId, string secret);

    /// <summary>Идемпотентно: нет ключа — не ошибка.</summary>
    void Delete(string accountId);
}

/// <summary>
/// Ключи — файлы <c>secrets\&lt;accountId&gt;.bin</c> в каталоге данных, содержимое — DPAPI (CurrentUser): расшифровать
/// может только тот же пользователь Windows на том же компьютере. Entropy привязывает шифротекст к rharness.
/// ? решение дочки: Credential Manager — позже при желании; для macOS понадобится Keychain-реализация <see cref="ISecretStore"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretStore(IFileSystem fileSystem, string directory) : ISecretStore
{
    private static readonly byte[] Entropy = "rharness/accounts/secret/v1"u8.ToArray();

    public string? Get(string accountId)
    {
        var path = PathOf(accountId);
        if (!fileSystem.FileExists(path))
        {
            return null;
        }

        using var stream = fileSystem.OpenRead(path);
        using var cipher = new MemoryStream();
        stream.CopyTo(cipher);
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(cipher.ToArray(), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException)
        {
            // чужой пользователь или компьютер, повреждённый файл — ключа у нас нет
            return null;
        }
    }

    public bool Exists(string accountId) => fileSystem.FileExists(PathOf(accountId));

    public void Set(string accountId, string secret) =>
        AtomicFile.WriteBytes(fileSystem, PathOf(accountId), ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Entropy, DataProtectionScope.CurrentUser));

    public void Delete(string accountId) => fileSystem.DeleteFile(PathOf(accountId));

    private string PathOf(string accountId) =>
        Path.Combine(directory, (AccountIds.IsValid(accountId) ? accountId : throw new ArgumentException($"Недопустимый id аккаунта «{accountId}».", nameof(accountId))) + ".bin");
}
