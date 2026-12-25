using System.Text.Json;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Разбор вывода <c>claude auth status</c> (Claude Code 2.1.229): JSON <c>{"loggedIn":bool,"authMethod","apiProvider"}</c>;
/// не залогинен — <c>loggedIn:false, authMethod:"none"</c> и код выхода 1. Команда проверяет только **наличие**
/// учётных данных в конфиге (и в env — поэтому ключи из окружения при запуске убираются), сервера не спрашивает.
/// </summary>
public static class ClaudeAuthStatus
{
    public const string LoggedInName = "loggedIn";

    public const string AuthMethodName = "authMethod";

    public const string ValidDetail = "вход через OAuth есть в родном конфиге";

    public const string InvalidDetail = "не залогинен";

    /// <summary>null — вывел не JSON без поля loggedIn.</summary>
    public static AccountValidation? Parse(string output, DateTimeOffset checkedAt)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty(LoggedInName, out var loggedIn)
                || loggedIn.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return null;
            }

            var method = document.RootElement.TryGetProperty(AuthMethodName, out var authMethod)
                && authMethod.ValueKind == JsonValueKind.String ? authMethod.GetString() : null;
            return loggedIn.GetBoolean()
                ? new AccountValidation(AccountStatus.Valid, method is null ? ValidDetail : $"{ValidDetail} ({method})", checkedAt)
                : new AccountValidation(AccountStatus.Invalid, InvalidDetail, checkedAt);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
