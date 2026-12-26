using System.Text.Json;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Читает родные файлы Claude Code ровно для того, чтобы узнать, <b>есть</b> ли OAuth-вход и чей он. Значения токенов
/// наружу не выносит: из <c>.credentials.json</c> важна только непустота accessToken, из <c>.claude.json</c> — почта.
/// Единственное исключение — <see cref="FindOAuthAccessToken"/> (R0.8c): токен целиком, только по явному запросу
/// <c>accounts/usage</c>, только чтение, в лог — никогда. Битый JSON или файл, занятый харнесом, читается как «нет записи»,
/// а не падает: чужой конфиг мы не чиним.
/// </summary>
public sealed class ClaudeCredentialReader(IFileSystem fileSystem)
{
    /// <summary>Ключ OAuth-токена в .credentials.json. Рядом лежит mcpOAuth — это токены MCP-плагинов, не аккаунт.</summary>
    public const string OAuthKeyName = "claudeAiOauth";

    public const string AccessTokenName = "accessToken";

    /// <summary>Когда access-токен истекает — epoch миллисекунды; Claude Code обновляет его сам (~60 мин), refresh одноразовый — мы его не трогаем.</summary>
    public const string ExpiresAtName = "expiresAt";

    /// <summary>Ключ записи об аккаунте («кто вошёл») в .claude.json.</summary>
    public const string AccountKeyName = "oauthAccount";

    public const string EmailName = "emailAddress";

    public const string DisplayNameName = "displayName";

    /// <summary>true — в .credentials.json есть запись claudeAiOauth с непустым accessToken.</summary>
    public bool HasOAuth(ClaudeConfigPaths paths) => Read(paths.CredentialsPath, HasOAuthToken);

    /// <summary>Access-токен OAuth для запроса лимитов (R0.8c) — null: файла, записи или токена нет.</summary>
    public OAuthAccessToken? FindOAuthAccessToken(ClaudeConfigPaths paths) =>
        Read(paths.CredentialsPath, root =>
            root.TryGetProperty(OAuthKeyName, out var oauth) && oauth.ValueKind == JsonValueKind.Object
            && Text(oauth, AccessTokenName) is { Length: > 0 } token
                ? new OAuthAccessToken(token, oauth.TryGetProperty(ExpiresAtName, out var expires) && expires.ValueKind == JsonValueKind.Number
                    && expires.TryGetInt64(out var millis)
                        ? DateTimeOffset.FromUnixTimeMilliseconds(millis)
                        : null)
                : null);

    /// <summary>Почта (или отображаемое имя) вошедшего из .claude.json; файла или записи нет — null.</summary>
    public string? FindAccountName(ClaudeConfigPaths paths) =>
        Read(paths.StatePath, root => root.TryGetProperty(AccountKeyName, out var account) && account.ValueKind == JsonValueKind.Object
            ? Text(account, EmailName) ?? Text(account, DisplayNameName)
            : null);

    private static bool HasOAuthToken(JsonElement root) =>
        root.TryGetProperty(OAuthKeyName, out var oauth)
        && oauth.ValueKind == JsonValueKind.Object
        && Text(oauth, AccessTokenName) is { Length: > 0 };

    private static string? Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Читает объект из JSON-файла и достаёт из него одно значение; нет файла / не JSON / занят — default.</summary>
    private T? Read<T>(string path, Func<JsonElement, T> selector)
    {
        try
        {
            if (!fileSystem.FileExists(path))
            {
                return default;
            }

            using var document = JsonDocument.Parse(fileSystem.ReadAllText(path));
            return document.RootElement.ValueKind == JsonValueKind.Object ? selector(document.RootElement) : default;
        }
        catch (JsonException)
        {
            return default;
        }
        catch (IOException)
        {
            return default;
        }
    }
}
