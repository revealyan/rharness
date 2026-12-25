using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using HarnessAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Провайдер аккаунтов на заготовках: detect — список из теста, materialize — словарь из теста;
/// validate и login — заготовки или то, что задано хуками (хост-тесты удерживают «окно входа» и отвечают статусом).</summary>
internal sealed class FakeAccountProvider : IAccountProvider
{
    public string Harness => HarnessCatalog.ClaudeCodeName;

    public List<HarnessAccount> Accounts { get; } = [];

    public Dictionary<string, string?> Materialized { get; } = [];

    public List<HarnessAccount> MaterializedFor { get; } = [];

    /// <summary>Что ответит validate; null — статус аккаунта как есть.</summary>
    public Func<HarnessAccount, CancellationToken, Task<AccountValidation>>? OnValidate { get; set; }

    /// <summary>Что ответит login; null — Failed сразу. Здесь можно задержать «окно входа» до завершения теста.</summary>
    public Func<CancellationToken, Task<LoginResult>>? OnLogin { get; set; }

    public Task<IReadOnlyList<HarnessAccount>> DetectAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<HarnessAccount>>(Accounts);

    public Task<AccountValidation> ValidateAsync(HarnessAccount account, CancellationToken cancellationToken = default) =>
        OnValidate?.Invoke(account, cancellationToken)
        ?? Task.FromResult(new AccountValidation(account.Status, null, DateTimeOffset.UtcNow));

    public Task<LoginResult> LoginAsync(CancellationToken cancellationToken = default) =>
        OnLogin?.Invoke(cancellationToken)
        ?? Task.FromResult(new LoginResult(LoginOutcome.Failed, null, null));

    public IReadOnlyDictionary<string, string?> Materialize(HarnessAccount account)
    {
        MaterializedFor.Add(account);
        return Materialized;
    }
}
