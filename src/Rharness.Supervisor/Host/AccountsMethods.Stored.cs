using Rharness.Protocol;
using Rharness.Supervisor.Accounts;
using WireProvider = Rharness.Protocol.AccountProvider;
using CoreProvider = Rharness.Supervisor.Accounts.AccountProvider;
using CoreKind = Rharness.Supervisor.Accounts.AccountKind;
using WireAccount = Rharness.Protocol.AccountInfo;

namespace Rharness.Supervisor.Host;

/// <summary>
/// R0.8a: именованные аккаунты — <c>accounts/create | update | delete</c> (docs/protocol.md, раздел 3). Секрет приходит
/// в params и сразу уходит в <see cref="ISecretStore"/>; в метаданные и ответы — никогда. Проверка, модели и база —
/// AccountsMethods.Models.cs.
/// </summary>
public sealed partial class AccountsMethods
{
    public Task<AccountResult> CreateAsync(AccountsCreateParams parms, CancellationToken ct)
    {
        var harness = RequireHarness(parms.Harness);
        var name = ResourceErrors.Require(parms.Name, "name").Trim();
        if (parms.Kind == Protocol.AccountKind.ApiKey)
        {
            var provider = parms.Provider is { } given ? given : throw ResourceErrors.Missing("provider");
            var key = ResourceErrors.Require(parms.ApiKey, "apiKey");
            var record = keyAccounts.Store.Add(new AccountRecord(
                keyAccounts.Store.NewId(), name, harness.Name, CoreKind.ApiKey, DateTime.UtcNow, (CoreProvider)provider, NormalizeBaseUrl(parms.BaseUrl)));
            keyAccounts.Secrets.Set(record.Id, key);
            return Task.FromResult(new AccountResult(ToWire(record)));
        }

        // native — родной конфиг харнеса под именем: ни провайдера, ни ключа
        return Task.FromResult(new AccountResult(ToWire(keyAccounts.Store.Add(
            new AccountRecord(keyAccounts.Store.NewId(), name, harness.Name, CoreKind.Native, DateTime.UtcNow)))));
    }

    public Task<AccountResult> UpdateAsync(AccountsUpdateParams parms, CancellationToken ct)
    {
        var record = RequireStored(parms.AccountId);
        var updated = record with
        {
            Name = parms.Name is null ? record.Name : ResourceErrors.Require(parms.Name, "name").Trim(),
            BaseUrl = parms.BaseUrl is null ? record.BaseUrl : NormalizeBaseUrl(parms.BaseUrl), // "" — сброс на стандартный
        };
        if (parms.ApiKey is { } key)
        {
            keyAccounts.Secrets.Set(record.Id, ResourceErrors.Require(key, "apiKey"));
        }

        if (parms.ApiKey is not null || updated.BaseUrl != record.BaseUrl)
        {
            keyAccounts.Providers.Forget(record.Id); // другой ключ или шлюз — старый список моделей неверен
            keyAccounts.Usage.Forget(record.Id); // и лимиты — тоже (R0.8c)
        }

        return Task.FromResult(new AccountResult(ToWire(keyAccounts.Store.Update(updated))));
    }

    /// <summary>Метаданные, секрет, кэш моделей и лимитов, каталог конфига харнеса и база харнесов, указывавшая на аккаунт.</summary>
    public Task<EmptyResult> DeleteAsync(AccountsDeleteParams parms, CancellationToken ct)
    {
        var record = RequireStored(parms.AccountId);
        keyAccounts.Store.Delete(record.Id);
        keyAccounts.Secrets.Delete(record.Id);
        keyAccounts.Providers.Forget(record.Id);
        keyAccounts.Usage.Forget(record.Id);
        keyAccounts.Defaults.ForgetAccount(record.Id);
        keyAccounts.FileSystem.DeleteDirectory(keyAccounts.Paths.ConfigDirectory(record.Id));
        return Task.FromResult(new EmptyResult());
    }

    /// <summary>База харнеса (features 4.6): <c>defaults/get</c> — без записи — все null.</summary>
    public Task<HarnessDefault> GetDefaultsAsync(DefaultsGetParams parms, CancellationToken ct)
    {
        var harness = RequireHarness(parms.Harness);
        var entry = keyAccounts.Defaults.Get(harness.Name);
        return Task.FromResult(new HarnessDefault(harness.Name, entry?.AccountId, entry?.Model));
    }

    /// <summary>База харнеса: <c>defaults/set</c>; аккаунт должен быть известен (<c>accounts/list</c>), иначе -32007.</summary>
    public async Task<HarnessDefault> SetDefaultsAsync(DefaultsSetParams parms, CancellationToken ct)
    {
        var harness = RequireHarness(parms.Harness);
        if (parms.AccountId is { } accountId && !await KnownAsync(accountId, ct))
        {
            throw ResourceErrors.AccountNotFound(accountId);
        }

        var entry = keyAccounts.Defaults.Set(harness.Name, parms.AccountId, parms.Model);
        return new HarnessDefault(harness.Name, entry.AccountId, entry.Model);
    }

    /// <summary>Аккаунт известен — именованный или native (кэш; пустой — читаем родные конфиги как в list).</summary>
    private async Task<bool> KnownAsync(string accountId, CancellationToken ct)
    {
        if (keyAccounts.Store.Find(accountId) is not null)
        {
            return true;
        }

        await EnsureNativeCachedAsync(ct);
        return cache.Find(accountId) is not null;
    }

    private AccountRecord RequireStored(string? accountId) =>
        keyAccounts.Store.Find(ResourceErrors.Require(accountId, "accountId")) ?? throw ResourceErrors.AccountNotFound(accountId!);

    /// <summary>null / пусто — стандартный для провайдера; иначе абсолютный http(s)-адрес без хвостового <c>/</c>.</summary>
    private static string? NormalizeBaseUrl(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return null;
        }

        var trimmed = baseUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw ResourceErrors.InvalidBaseUrl();
        }

        return trimmed;
    }

    /// <summary>Ядро → протокол: для apiKey — провайдер, baseUrl, hasKey (файл секрета на месте, без расшифровки); для native — source config.</summary>
    private WireAccount ToWire(AccountRecord record)
    {
        var kind = (Protocol.AccountKind)record.Kind;
        var status = (Protocol.AccountStatus)record.Status;
        return kind == Protocol.AccountKind.ApiKey
            ? new WireAccount(record.Id, record.Harness, record.Name, kind, status, record.LastError, null,
                record.Provider is { } provider ? (WireProvider)provider : null, record.BaseUrl, keyAccounts.Secrets.Exists(record.Id),
                record.CreatedAt, record.LastValidatedAt, record.LastError)
            : new WireAccount(record.Id, record.Harness, record.Name, kind, status, record.LastError, Protocol.AccountSource.Config,
                null, null, null, record.CreatedAt, record.LastValidatedAt, record.LastError);
    }
}
