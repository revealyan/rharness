using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using HarnessAccount = Rharness.Supervisor.Accounts.AccountInfo;

namespace Rharness.Supervisor.Tests.Sessions;

/// <summary>Провайдер аккаунтов на заготовках: detect — список из теста, materialize — словарь из теста.</summary>
internal sealed class FakeAccountProvider : IAccountProvider
{
    public string Harness => HarnessCatalog.ClaudeCodeName;

    public List<HarnessAccount> Accounts { get; } = [];

    public Dictionary<string, string?> Materialized { get; } = [];

    public List<HarnessAccount> MaterializedFor { get; } = [];

    public Task<IReadOnlyList<HarnessAccount>> DetectAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<HarnessAccount>>(Accounts);

    public Task<AccountValidation> ValidateAsync(HarnessAccount account, CancellationToken cancellationToken = default) =>
        Task.FromResult(new AccountValidation(account.Status, null, DateTimeOffset.UtcNow));

    public Task<LoginResult> LoginAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new LoginResult(Rharness.Supervisor.Accounts.LoginOutcome.Failed, null, null));

    public IReadOnlyDictionary<string, string?> Materialize(HarnessAccount account)
    {
        MaterializedFor.Add(account);
        return Materialized;
    }
}
