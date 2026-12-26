using System.Text;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>Id именованных аккаунтов: непрозрачная строка вида <c>acc_7f3a9c2d1e4b</c>; годится именем файла секрета.</summary>
public static class AccountIds
{
    public const string Prefix = "acc_";

    public static string New() => Prefix + Guid.NewGuid().ToString("N")[..12];

    /// <summary>Только буквы, цифры, <c>_</c> и <c>-</c>, не длиннее 64 — id становится именем файла, поэтому строго.</summary>
    public static bool IsValid(string? accountId) =>
        accountId is { Length: > 0 and <= 64 } && accountId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}

/// <summary>
/// Раскладка блока Accounts внутри каталога данных (<c>%LOCALAPPDATA%\rharness-data</c>): <c>accounts.json</c> —
/// метаданные именованных аккаунтов, <c>defaults.json</c> — база харнесов, <c>secrets\</c> — ключи (DPAPI),
/// <c>accounts\&lt;id&gt;\</c> — пустой каталог конфига харнеса под аккаунт (CLAUDE_CONFIG_DIR).
/// </summary>
public sealed class AccountPaths(IPathProvider paths)
{
    public const string AccountsFileName = "accounts.json";

    public const string DefaultsFileName = "defaults.json";

    public const string SecretsDirectoryName = "secrets";

    public const string ConfigsDirectoryName = "accounts";

    public string Root => paths.Root;

    public string AccountsFile => Path.Combine(paths.Root, AccountsFileName);

    public string DefaultsFile => Path.Combine(paths.Root, DefaultsFileName);

    public string SecretsDirectory => Path.Combine(paths.Root, SecretsDirectoryName);

    /// <summary>Каталог конфига харнеса для apiKey-аккаунта — свой на аккаунт, родной ~/.claude не подмешивается.</summary>
    public string ConfigDirectory(string accountId) => Path.Combine(paths.Root, ConfigsDirectoryName, accountId);

    /// <summary>CODEX_HOME apiKey-аккаунта Codex (R0.11a): внутри каталога аккаунта, config.toml и auth.json — в нём; удаляется вместе с аккаунтом.</summary>
    public string CodexHomeDirectory(string accountId) => Path.Combine(ConfigDirectory(accountId), "codex");
}

/// <summary>
/// Атомарная запись файла: пишем в <c>&lt;path&gt;.tmp</c>, затем <see cref="IFileSystem.Replace"/> — читатель никогда
/// не видит половину файла, падение посреди записи не портит прежнее содержимое.
/// </summary>
public static class AtomicFile
{
    public const string TemporarySuffix = ".tmp";

    public static void WriteBytes(IFileSystem fileSystem, string path, byte[] bytes)
    {
        fileSystem.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + TemporarySuffix;
        using (var stream = fileSystem.OpenWrite(temporary))
        {
            stream.Write(bytes);
        }

        fileSystem.Replace(temporary, path);
    }

    public static void WriteText(IFileSystem fileSystem, string path, string text) => WriteBytes(fileSystem, path, Encoding.UTF8.GetBytes(text));
}
