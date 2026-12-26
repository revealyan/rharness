using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Материализация именованного аккаунта (features 4.12) — env для спеки запуска, по харнесу аккаунта (decisions.md,
/// ответ 9: материализация — по харнесу, не по аккаунту): <c>claude</c> — здесь, <c>codex</c> — AccountMaterializer.Codex.cs.
/// Claude Code: <list type="bullet">
/// <item><c>apiKey</c>: ключ — в <c>ANTHROPIC_API_KEY</c> (anthropic, заголовок x-api-key) или <c>ANTHROPIC_AUTH_TOKEN</c>
/// (zai, openai — Bearer; z.ai так документирован для Claude Code); <c>ANTHROPIC_BASE_URL</c> — свой или стандартный
/// провайдера (для anthropic без своего — переменная снимается); <c>CLAUDE_CONFIG_DIR</c> — пустой каталог аккаунта,
/// чтобы родной ~/.claude (OAuth, настройки) не подмешивался.</item>
/// <item><c>native</c>: как сейчас — только убрать env-ключи, родной конфиг харнеса наследуется.</item>
/// </list>
/// Вторая переменная ключа всегда снимается (null) — унаследованный из окружения ключ не просочится. Ключ читается из
/// <see cref="ISecretStore"/> в момент вызова и никуда не пишется — в исключениях только id аккаунта.
/// </summary>
public sealed partial class AccountMaterializer(AccountStore store, ISecretStore secrets, AccountPaths paths, IFileSystem fileSystem)
{
    public const string ApiKeyVariable = "ANTHROPIC_API_KEY";

    public const string AuthTokenVariable = "ANTHROPIC_AUTH_TOKEN";

    public const string BaseUrlVariable = "ANTHROPIC_BASE_URL";

    public const string ConfigDirVariable = "CLAUDE_CONFIG_DIR";

    public AccountRecord? Find(string accountId) => store.Find(accountId);

    /// <summary>Env по id; аккаунта или ключа нет — <see cref="AccountMaterializationException"/> (вызывающий превратит в ACCOUNT_NOT_FOUND).</summary>
    public IReadOnlyDictionary<string, string?> Materialize(string accountId) =>
        store.Find(accountId) is { } record ? Materialize(record) : throw new AccountMaterializationException(accountId, "Аккаунт удалён.");

    /// <param name="harness">Харнес, под который материализуем (сессии); null — харнес аккаунта. Ответ 9: один аккаунт
    /// кормит несколько харнесов, значит смотрим на харнес сессии, а не на поле аккаунта.</param>
    public IReadOnlyDictionary<string, string?> Materialize(AccountRecord record, string? harness = null)
    {
        var target = harness ?? record.Harness;
        return string.Equals(target, HarnessCatalog.CodexName, StringComparison.OrdinalIgnoreCase)
            ? MaterializeCodex(record)
            : MaterializeClaude(record, target);
    }

    private IReadOnlyDictionary<string, string?> MaterializeClaude(AccountRecord record, string harness)
    {
        if (!string.Equals(harness, HarnessCatalog.ClaudeCodeName, StringComparison.OrdinalIgnoreCase))
        {
            throw new AccountMaterializationException(record.Id, $"Материализация аккаунтов для харнеса {harness} не сделана.");
        }

        var env = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [ApiKeyVariable] = null,
            [AuthTokenVariable] = null,
            [BaseUrlVariable] = null,
        };
        if (record.Kind == AccountKind.Native)
        {
            return env;
        }

        var provider = record.Provider ?? throw new AccountMaterializationException(record.Id, "У аккаунта не задан провайдер.");
        var key = secrets.Get(record.Id) ?? throw new AccountMaterializationException(record.Id, "Ключ не найден — создайте аккаунт заново.");
        var baseUrl = ProviderEndpoints.EffectiveBaseUrl(provider, record.BaseUrl);
        env[provider == AccountProvider.Anthropic ? ApiKeyVariable : AuthTokenVariable] = key;
        if (provider != AccountProvider.Anthropic || !string.IsNullOrWhiteSpace(record.BaseUrl))
        {
            env[BaseUrlVariable] = baseUrl;
        }

        var configDirectory = paths.ConfigDirectory(record.Id);
        fileSystem.CreateDirectory(configDirectory);
        env[ConfigDirVariable] = configDirectory;
        return env;
    }
}
