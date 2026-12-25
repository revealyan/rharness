using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Аккаунты Claude Code (АДР-005: находим готовые, логиниться заново не заставляем). Detect: OAuth в
/// <c>.credentials.json</c> и ключи в окружении (<c>ANTHROPIC_API_KEY</c> / <c>ANTHROPIC_AUTH_TOKEN</c>).
/// Login: родной вход в новом окне. Материализация: env для спеки запуска. Проверка — <see cref="ValidateAsync"/>
/// во второй части. Секреты не хранит: в каждый момент читает из источника, наружу отдаёт только маску.
/// </summary>
public sealed partial class ClaudeAccountProvider(
    IFileSystem fileSystem,
    IEnvironmentProvider environment,
    IProcessRunner runner,
    Func<HttpClient> httpClientFactory,
    ILoginWindow loginWindow,
    Func<HarnessPaths?> currentInstall)
{
    /// <summary>Ид харнеса на проводе (docs/protocol.md).</summary>
    public const string HarnessId = "claude";

    public const string OAuthAccountId = "claude:oauth";

    public const string ApiKeyId = "claude:apiKey";

    public const string OAuthAccountName = "Claude Code (OAuth)";

    public const string ApiKeyVariable = "ANTHROPIC_API_KEY";

    public const string AuthTokenVariable = "ANTHROPIC_AUTH_TOKEN";

    public const string BaseUrlVariable = "ANTHROPIC_BASE_URL";

    public const string PathVariable = "PATH";

    /// <summary>Переменная с путём cmd.exe — им открывается окно входа.</summary>
    public const string ComSpecVariable = "ComSpec";

    /// <summary>Заголовок окна входа; пустым быть не может — тогда start принял бы за заголовок саму команду.</summary>
    public const string LoginWindowTitle = "rharness";

    /// <summary>Харнес закреплён — автообновление выключаем и в служебных запусках (АДР-005).</summary>
    public const string DisableAutoUpdaterVariable = "DISABLE_AUTOUPDATER";

    private readonly ClaudeCredentialReader reader = new(fileSystem);

    public string Harness => HarnessId;

    public Task<IReadOnlyList<AccountInfo>> DetectAsync(CancellationToken cancellationToken = default)
    {
        var paths = ClaudeConfigPaths.Resolve(environment);
        var accounts = new List<AccountInfo>(2);
        if (reader.HasOAuth(paths))
        {
            var name = reader.FindAccountName(paths) ?? OAuthAccountName;
            accounts.Add(new AccountInfo(OAuthAccountId, HarnessId, name, AccountKind.OAuth, AccountSource.Config, Detail: paths.CredentialsPath));
        }

        if (FindApiKey() is { } key)
        {
            accounts.Add(new AccountInfo(
                ApiKeyId,
                HarnessId,
                $"Claude Code ({key.Name})",
                AccountKind.ApiKey,
                AccountSource.Env,
                Detail: "переменная окружения " + key.Name,
                SecretMask: SecretMask.Of(key.Value)));
        }

        return Task.FromResult<IReadOnlyList<AccountInfo>>(accounts);
    }

    public IReadOnlyDictionary<string, string?> Materialize(AccountInfo account)
    {
        if (account.Harness != HarnessId)
        {
            throw new ArgumentException($"Аккаунт {account.Id} принадлежит харнесу {account.Harness}, а не {HarnessId}.", nameof(account));
        }

        if (account.Kind == AccountKind.OAuth)
        {
            // OAuth лежит в родном конфиге и наследуется сам; env-ключи убираем, чтобы харнес не предпочёл их.
            return new Dictionary<string, string?> { [ApiKeyVariable] = null, [AuthTokenVariable] = null };
        }

        var key = FindApiKey()
            ?? throw new AccountMaterializationException(account.Id, "Переменная окружения с ключом больше не задана.");
        return new Dictionary<string, string?>
        {
            [key.Name] = key.Value,
            [BaseUrlVariable] = environment.GetEnvironmentVariable(BaseUrlVariable),
        };
    }

    public async Task<LoginResult> LoginAsync(CancellationToken cancellationToken = default)
    {
        var install = currentInstall();
        if (install is null)
        {
            return new LoginResult(LoginOutcome.Failed, null, "Claude Code не установлен — открыть вход нечем.");
        }

        var window = await loginWindow.RunAsync(CmdExe(), LoginArguments(install.EntryPoint), CliEnvironment(install), cancellationToken);
        var oauth = (await DetectAsync(cancellationToken)).FirstOrDefault(account => account.Kind == AccountKind.OAuth);
        if (oauth is { } account)
        {
            return new LoginResult(LoginOutcome.LoggedIn, account, null);
        }

        // Код выхода при закрытии окна крестиком бывает ненулевым — поэтому «не открылось» узнаём по выводу start.
        return string.IsNullOrWhiteSpace(window.OutputTail)
            ? new LoginResult(LoginOutcome.Cancelled, null, "Окно входа закрыто без входа.")
            : new LoginResult(LoginOutcome.Failed, null, $"Окно входа не открылось (код {window.ExitCode}): {window.OutputTail}");
    }

    private string CmdExe() => environment.GetEnvironmentVariable(ComSpecVariable) ?? "cmd.exe";

    /// <summary><c>/c start "rharness" /wait "&lt;claude.cmd&gt;" login</c>: start открывает окно и оставляет его открытым.</summary>
    internal static string LoginArguments(string entryPoint) => $"/c start \"{LoginWindowTitle}\" /wait \"{entryPoint}\" login";

    /// <summary>
    /// Окружение CLI установленного харнеса: приватный Node первым в PATH (cmd-обёртка ищет node в PATH), автообновление
    /// выключено, env-ключи убраны — иначе auth status и login смотрят на них, а не на OAuth в родном конфиге.
    /// </summary>
    private IReadOnlyDictionary<string, string?> CliEnvironment(HarnessPaths install)
    {
        var nodeDirectory = Path.GetDirectoryName(install.NodeExecutable)!;
        var path = environment.GetEnvironmentVariable(PathVariable);
        return new Dictionary<string, string?>
        {
            [PathVariable] = path is null ? nodeDirectory : nodeDirectory + Path.PathSeparator + path,
            [DisableAutoUpdaterVariable] = "1",
            [ApiKeyVariable] = null,
            [AuthTokenVariable] = null,
        };
    }

    /// <summary>Ключ из окружения: ANTHROPIC_API_KEY, иначе ANTHROPIC_AUTH_TOKEN (шлюз); нет — null.</summary>
    private (string Name, string Value)? FindApiKey()
    {
        foreach (var name in new[] { ApiKeyVariable, AuthTokenVariable })
        {
            if (environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
            {
                return (name, value);
            }
        }

        return null;
    }
}
