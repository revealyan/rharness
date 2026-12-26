using System.Globalization;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Каталог Codex для apiKey-аккаунта — <c>CODEX_HOME = accounts\&lt;id&gt;\codex\</c> (docs/blocks.md, АДР-007):
/// <c>config.toml</c> (хранилище секретов — файл, без проверки обновлений, базовая политика прав, провайдер и модель),
/// <c>auth.json</c> (<c>OPENAI_API_KEY</c> — встроенный провайдер openai; Codex сам хранит так ключ при
/// <c>cli_auth_credentials_store = "file"</c>), <c>models.json</c> (каталог моделей GLM — Z.ai требует его для Codex).
/// Форматы сверены с config-reference Codex 0.180.0 и docs.z.ai/devpack/tool/codex.
/// </summary>
public static class CodexConfig
{
    public const string HomeVariable = "CODEX_HOME";

    /// <summary>Ключ встроенного провайдера <c>openai</c>: env и auth.json — оба, надёжнее.</summary>
    public const string ApiKeyVariable = "OPENAI_API_KEY";

    /// <summary>env_key кастомного провайдера zai (config-reference: env_key предпочтительнее experimental_bearer_token).</summary>
    public const string ZaiKeyVariable = "ZAI_API_KEY";

    public const string ZaiProviderId = "zai";

    /// <summary>Responses-протокол Z.ai — Codex умеет только wire_api = "responses" (docs.z.ai: «Codex requires a dedicated OpenAI Responses protocol endpoint»).</summary>
    public const string ZaiBaseUrl = "https://api.z.ai/api/v1";

    /// <summary>Модель по умолчанию для провайдера zai (docs.z.ai/devpack/tool/codex): дефолт Codex (gpt-*) у Z.ai нет.</summary>
    public const string ZaiDefaultModel = "glm-5.4";

    public const string ConfigFileName = "config.toml";

    public const string AuthFileName = "auth.json";

    public const string CatalogFileName = "models.json";

    /// <summary>Базовая политика в config.toml — пресет «Auto» Codex; session/start передаёт свою в thread/start.</summary>
    public const string DefaultApprovalPolicy = "on-request";

    public const string DefaultSandbox = "workspace-write";

    /// <summary>Пишет каталог целиком (идемпотентно): config.toml, auth.json (только openai), models.json (только zai).</summary>
    public static void Materialize(IFileSystem fileSystem, string home, AccountProvider provider, string key, string? model)
    {
        fileSystem.CreateDirectory(home);
        fileSystem.WriteAllText(Path.Combine(home, ConfigFileName), ConfigToml(provider, model, home));
        switch (provider)
        {
            case AccountProvider.Openai:
                fileSystem.WriteAllText(Path.Combine(home, AuthFileName), AuthJson(key));
                break;
            case AccountProvider.Zai:
                fileSystem.WriteAllText(Path.Combine(home, CatalogFileName), ModelsCatalogJson());
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(provider), provider, "Материализация Codex: провайдер не поддерживается.");
        }
    }

    /// <param name="baseUrl">Свой Responses-адрес аккаунта (иначе — стандартный Z.ai); для openai не используется.</param>
    public static string ConfigToml(AccountProvider provider, string? model, string home, string? baseUrl = null)
    {
        var builder = new System.Text.StringBuilder();
        builder.AppendLine("# rharness: CODEX_HOME аккаунта (docs/blocks.md). Пересобирается при каждом запуске сессии.");
        builder.AppendLine("cli_auth_credentials_store = \"file\"");
        builder.AppendLine("check_for_update_on_startup = false");
        builder.AppendLine("approval_policy = \"" + DefaultApprovalPolicy + "\"");
        builder.AppendLine("sandbox_mode = \"" + DefaultSandbox + "\"");
        if (provider == AccountProvider.Openai)
        {
            if (!string.IsNullOrWhiteSpace(model))
            {
                builder.AppendLine("model = " + TomlString(model));
            }

            return builder.ToString();
        }

        builder.AppendLine("model_provider = \"" + ZaiProviderId + "\"");
        builder.AppendLine("model = " + TomlString(string.IsNullOrWhiteSpace(model) ? ZaiDefaultModel : model));
        builder.AppendLine("model_catalog_json = '" + Path.Combine(home, CatalogFileName) + "'"); // literal-строка TOML: обратные косые черты как есть
        builder.AppendLine();
        builder.AppendLine("[model_providers." + ZaiProviderId + "]");
        builder.AppendLine("name = \"Z.ai\"");
        builder.AppendLine("base_url = " + TomlString(string.IsNullOrWhiteSpace(baseUrl) ? ZaiBaseUrl : baseUrl));
        builder.AppendLine("env_key = \"" + ZaiKeyVariable + "\"");
        builder.AppendLine("wire_api = \"responses\"");
        return builder.ToString();
    }

    /// <summary><c>AuthDotJson</c> Codex: <c>{"OPENAI_API_KEY": "…", "last_refresh": "…"}</c>; auth_mode Codex допишет сам.</summary>
    public static string AuthJson(string key) =>
        "{\"OPENAI_API_KEY\":" + JsonString(key) + ",\"last_refresh\":\"" + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) + "\"}";

    /// <summary>Каталог моделей GLM для Codex — как в документации Z.ai (одна запись на модель, флаговая glm-5.4).</summary>
    public static string ModelsCatalogJson() => """
        {"models":[{"slug":"glm-5.4","display_name":"glm-5.4","description":"Z.ai's latest flagship model","default_reasoning_level":"max","supported_reasoning_levels":[{"effort":"low","description":"Light reasoning"},{"effort":"high","description":"Enhanced reasoning"},{"effort":"max","description":"Deep reasoning"}],"shell_type":"shell_command","visibility":"list","supported_in_api":true,"priority":0,"base_instructions":"","supports_reasoning_summaries":true,"default_reasoning_summary":"none","support_verbosity":false,"apply_patch_tool_type":"freeform","truncation_policy":{"mode":"bytes","limit":10000},"context_window":1048576,"max_context_window":1048576,"effective_context_window_percent":95,"supports_parallel_tool_calls":true,"experimental_supported_tools":[],"input_modalities":["text","image"]}]}
        """;

    /// <summary>Базовая строка TOML в кавычках: экранируются обратная косая черта и кавычка.</summary>
    private static string TomlString(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static string JsonString(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
