namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Access-токен OAuth из родного <c>.credentials.json</c> — только для одного запроса лимитов (<c>accounts/usage</c>, R0.8c):
/// прочли, отправили в заголовок, забыли. Живёт ~60 минут; обновляет его только сам Claude Code — refresh-токен одноразовый,
/// потратив его, мы бы сломали вход хозяину, поэтому протухший токен — не ошибка аккаунта, а «откройте Claude Code».
/// </summary>
public sealed record OAuthAccessToken(string Value, DateTimeOffset? ExpiresAt)
{
    public bool IsExpired(DateTimeOffset now) => ExpiresAt is { } at && at <= now;
}
