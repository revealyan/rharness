namespace Rharness.Supervisor.Host;

/// <summary>
/// Аргументы командной строки rharness-supervisor. Продукт (режим child, АДР-002) запускается без аргументов;
/// оба ключа — для живых проб и будущего standalone: подменить, где лежат установки харнесов, и запустить харнес
/// готовым exe вместо изолированной установки.
/// </summary>
/// <param name="Root">Домашний каталог rharness вместо <c>%LOCALAPPDATA%\rharness</c> (<c>--root</c>).</param>
/// <param name="HarnessExe">Запускать харнес этим exe напрямую (нативный, без приватного Node и cli.js) — <c>--harness-exe</c>;
/// null — изолированная установка по каталогу (АДР-005).</param>
public sealed record SupervisorArguments(string? Root, string? HarnessExe)
{
    public const string RootOption = "--root";

    public const string HarnessExeOption = "--harness-exe";

    /// <summary>Неизвестный ключ или ключ без значения — ошибка запуска (код 2 покажет Program).</summary>
    public static SupervisorArguments Parse(string[] args)
    {
        string? root = null, harnessExe = null;
        for (var i = 0; i < args.Length; i++)
        {
            var value = i + 1 < args.Length ? args[i + 1] : null;
            switch (args[i])
            {
                case RootOption when value is not null:
                    root = value;
                    i++;
                    break;
                case HarnessExeOption when value is not null:
                    harnessExe = value;
                    i++;
                    break;
                default:
                    throw new ArgumentException($"Неизвестный аргумент или нет значения: {args[i]}", nameof(args));
            }
        }

        return new SupervisorArguments(root, harnessExe);
    }
}
