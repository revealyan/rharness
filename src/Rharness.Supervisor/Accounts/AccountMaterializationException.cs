namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Материализация невозможна — источник секрета исчез (переменную окружения убрали). В сообщении только ид аккаунта
/// и причина: секрет в него по построению не попадает.
/// </summary>
public sealed class AccountMaterializationException(string accountId, string message) : Exception(message)
{
    public string AccountId { get; } = accountId;
}
