using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Материализация аккаунта Codex (R0.11a, АДР-007): <c>CODEX_HOME</c> на наш каталог <c>accounts\&lt;id&gt;\codex\</c>
/// с config.toml и auth.json/models.json (<see cref="CodexConfig"/>), ключ — env-переменной: <c>openai</c> →
/// <c>OPENAI_API_KEY</c> (+ auth.json), <c>zai</c> → <c>ZAI_API_KEY</c> (env_key кастомного провайдера с Responses-
/// эндпоинтом Z.ai). <c>anthropic</c> Codex не говорит — авторутинг (ответ 9) не сделан: допуск сессии отвечает
/// NOT_SUPPORTED <c>codex:anthropic</c> раньше, сюда это не доходит. Native — родной ~/.codex наследуется, наши
/// переменные и чужой CODEX_HOME снимаются. Чужие ключи (обе переменных) всегда снимаются — как у Claude.
/// </summary>
public sealed partial class AccountMaterializer
{
    private IReadOnlyDictionary<string, string?> MaterializeCodex(AccountRecord record)
    {
        var env = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [CodexConfig.ApiKeyVariable] = null,
            [CodexConfig.ZaiKeyVariable] = null,
            [CodexConfig.HomeVariable] = null,
        };
        if (record.Kind == AccountKind.Native)
        {
            return env;
        }

        var provider = record.Provider ?? throw new AccountMaterializationException(record.Id, "У аккаунта не задан провайдер.");
        if (!HarnessProviders.IsSupported(HarnessCatalog.CodexName, provider))
        {
            throw new AccountMaterializationException(record.Id, $"Codex не работает с провайдером {provider}.");
        }

        var key = secrets.Get(record.Id) ?? throw new AccountMaterializationException(record.Id, "Ключ не найден — создайте аккаунт заново.");
        var home = paths.CodexHomeDirectory(record.Id);
        CodexConfig.Materialize(fileSystem, home, provider, key, model: null);
        env[CodexConfig.HomeVariable] = home;
        env[provider == AccountProvider.Openai ? CodexConfig.ApiKeyVariable : CodexConfig.ZaiKeyVariable] = key;
        if (provider == AccountProvider.Zai && !string.IsNullOrWhiteSpace(record.BaseUrl))
        {
            // свой адрес аккаунта подменяет Responses-эндпоинт Z.ai
            fileSystem.WriteAllText(Path.Combine(home, CodexConfig.ConfigFileName), CodexConfig.ConfigToml(provider, null, home, ProviderEndpoints.EffectiveBaseUrl(provider, record.BaseUrl)));
        }

        return env;
    }
}
