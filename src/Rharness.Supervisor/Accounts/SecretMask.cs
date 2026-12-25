namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Маска секрета для UI и логов: видно только последние 4 символа. Из префикса показываем лишь известный
/// публичный «sk-» — по нему ключ опознаёт человек, но ничего не утечёт.
/// </summary>
public static class SecretMask
{
    /// <summary>Публичный префикс ключей Anthropic.</summary>
    public const string KeyPrefix = "sk-";

    /// <summary>Сколько последних символов видно.</summary>
    public const int TailLength = 4;

    /// <summary>Короче этого — показываем только многоточие: хвост почти целиком выдал бы короткий секрет.</summary>
    public const int MinimumLength = 8;

    public const string Empty = "…";

    public static string Of(string? secret)
    {
        if (string.IsNullOrEmpty(secret) || secret.Length < MinimumLength)
        {
            return Empty;
        }

        var prefix = secret.StartsWith(KeyPrefix, StringComparison.Ordinal) ? KeyPrefix : string.Empty;
        return prefix + Empty + secret[^TailLength..];
    }
}
