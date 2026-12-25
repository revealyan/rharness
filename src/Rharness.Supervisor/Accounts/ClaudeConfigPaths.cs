using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>
/// Где Claude Code хранит учётные данные и состояние. По умолчанию — <c>~/.claude/.credentials.json</c> (OAuth-токен)
/// и <c>~/.claude.json</c> (в том числе кто вошёл); с <c>CLAUDE_CONFIG_DIR</c> оба файла лежат в этом каталоге.
/// </summary>
public sealed record ClaudeConfigPaths(string ConfigDirectory, string CredentialsPath, string StatePath)
{
    public const string CredentialsFileName = ".credentials.json";

    public const string StateFileName = ".claude.json";

    public const string ConfigDirectoryVariable = "CLAUDE_CONFIG_DIR";

    /// <summary>Домашний каталог на Windows; ~/.claude считается от него.</summary>
    public const string HomeVariable = "USERPROFILE";

    public const string DefaultDirectoryName = ".claude";

    public static ClaudeConfigPaths Resolve(IEnvironmentProvider environment)
    {
        var home = environment.GetEnvironmentVariable(HomeVariable) ?? string.Empty;
        var directory = environment.GetEnvironmentVariable(ConfigDirectoryVariable);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            return new ClaudeConfigPaths(directory, Path.Combine(directory, CredentialsFileName), Path.Combine(directory, StateFileName));
        }

        directory = Path.Combine(home, DefaultDirectoryName);
        return new ClaudeConfigPaths(directory, Path.Combine(directory, CredentialsFileName), Path.Combine(home, StateFileName));
    }
}
