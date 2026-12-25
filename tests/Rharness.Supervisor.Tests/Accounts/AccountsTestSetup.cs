using System.Net;
using Rharness.Supervisor.Accounts;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>Переменные окружения — словарь; из процесса тестов ничего не читает.</summary>
public sealed class FakeEnvironmentProvider : IEnvironmentProvider
{
    public Dictionary<string, string?> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? GetEnvironmentVariable(string name) => Values.TryGetValue(name, out var value) ? value : null;
}

/// <summary>Окно входа не открывает: запоминает команду и окружение, отвечает заготовкой.</summary>
public sealed class FakeLoginWindow : ILoginWindow
{
    public List<(string FileName, string Arguments, IReadOnlyDictionary<string, string?> Environment)> Runs { get; } = [];

    /// <summary>Что ответить; null — код 0 без вывода. Вызывается в момент «закрытия окна» — здесь можно изменить фейки.</summary>
    public Func<Task<LoginWindowResult>>? OnRun { get; set; }

    public Task<LoginWindowResult> RunAsync(
        string fileName,
        string arguments,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken)
    {
        Runs.Add((fileName, arguments, environment));
        return OnRun?.Invoke() ?? Task.FromResult(new LoginWindowResult(0, null));
    }
}

/// <summary>
/// Блок Accounts на фейках: дом в несуществующем каталоге, диск — память, env — словарь, окно входа, процессы и
/// http — заглушки. Реальная сеть не используется; ключи фиктивные.
/// </summary>
public sealed class AccountsTestSetup
{
    public const string Home = @"C:\Users\tester";

    public const string InstallDirectory = @"C:\rharness-test\harnesses\claude\2.1.354";

    public const string NodeExecutable = @"C:\rharness-test\runtime\node\v26.15.1\node.exe";

    /// <summary>Фиктивный OAuth-токен — той же формы, что настоящий.</summary>
    public const string OAuthToken = "sk-ant-oat01-abcdefghijklmnopqrstuvwxyz0123456789ABCDEFGHIJKLMNOP";

    /// <summary>Фиктивный ключ API.</summary>
    public const string ApiKey = "sk-ant-api03-abcdefghijklmnopqrstuvwxyz0123456789ABCDEFGHIJKLMNOP";

    public FakeEnvironmentProvider Environment { get; } = new();

    public TestFileSystem FileSystem { get; } = new();

    public FakeProcessRunner Runner { get; } = new();

    public FakeHttpMessageHandler Http { get; }

    public FakeLoginWindow LoginWindow { get; } = new();

    /// <summary>Установленный харнес; null — «не установлен».</summary>
    public HarnessPaths? Install { get; set; }

    public ClaudeAccountProvider Provider { get; }

    public AccountsTestSetup(FakeHttpMessageHandler? http = null)
    {
        Http = http ?? FakeHttpMessageHandler.ReturningBytes([]);
        Environment.Values["USERPROFILE"] = Home;
        Environment.Values["PATH"] = @"C:\Windows\system32;C:\Windows";
        Provider = new ClaudeAccountProvider(FileSystem, Environment, Runner, Http.CreateClient, LoginWindow, () => Install);
    }

    public string CredentialsPath => Path.Combine(Home, ".claude", ".credentials.json");

    public string StatePath => Path.Combine(Home, ".claude.json");

    public string EntryPoint => Path.Combine(InstallDirectory, HarnessCatalog.ClaudeCodeEntryPoint);

    public string NodeDirectory => Path.GetDirectoryName(NodeExecutable)!;

    /// <summary>Родной конфиг с OAuth-токеном (как после claude login); email — в ~/.claude.json.</summary>
    public void AddOAuth(string? email = "tester@example.com")
    {
        FileSystem.WriteAllText(
            CredentialsPath,
            "{\"mcpOAuth\":{\"plugin:x|1\":{\"access\":\"mcp-secret\"}},\"claudeAiOauth\":{\"accessToken\":\"" + OAuthToken
                + "\",\"refreshToken\":\"refresh-abcdefghijklmnopqrstuvwxyz0123456789\",\"expiresAt\":1800000000,\"scopes\":[\"user:inference\"]}}");
        if (email is not null)
        {
            FileSystem.WriteAllText(StatePath, "{\"hasCompletedOnboarding\":true,\"oauthAccount\":{\"emailAddress\":\"" + email + "\",\"displayName\":\"Tester\"}}");
        }
    }

    public void UseApiKey(string value = ApiKey) => Environment.Values[ClaudeAccountProvider.ApiKeyVariable] = value;

    public void InstallClaude() => Install = new HarnessPaths("claude", "2.1.354", InstallDirectory, EntryPoint, NodeExecutable);

    /// <summary>Аккаунт-ключ без секрета — как его вернул бы detect.</summary>
    public static AccountInfo ApiKeyAccount { get; } = new("claude:apiKey", "claude", "key", AccountKind.Native, AccountSource.Env);

    /// <summary>OAuth-аккаунт без секрета — как его вернул бы detect.</summary>
    public static AccountInfo OAuthAccount { get; } = new("claude:oauth", "claude", "oauth", AccountKind.Native, AccountSource.Config);

    /// <summary>Http отвечает заданным кодом с пустым телом.</summary>
    public static FakeHttpMessageHandler Status(HttpStatusCode code) => new(_ => Task.FromResult(new HttpResponseMessage(code)));
}
