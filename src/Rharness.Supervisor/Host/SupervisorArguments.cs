using System.Globalization;
using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Аргументы командной строки rharness-supervisor. Продукт в режиме child (АДР-002) запускается без аргументов;
/// <c>--root</c> и <c>--harness-exe</c> — живые пробы и тесты. Режим standalone (R0.5b): <c>--standalone</c> — слушать
/// именованный пайп вместо stdin/stdout (сессии переживают закрытие окна); <c>--pipe</c> — имя пайпа (по умолчанию
/// один на пользователя, <see cref="SupervisorPipeName.Default"/>); <c>--idle-timeout</c> — сколько минут жить без
/// клиентов и живых сессий (по умолчанию <see cref="DefaultIdleTimeoutMinutes"/>, потом корректный выход с кодом 0).
/// </summary>
/// <param name="Root">Домашний каталог rharness вместо <c>%LOCALAPPDATA%\rharness</c> (<c>--root</c>).</param>
/// <param name="HarnessExe">Запускать харнес этим exe напрямую (нативный, без приватного Node и cli.js) — <c>--harness-exe</c>;
/// null — изолированная установка по каталогу (АДР-005).</param>
/// <param name="Standalone">Режим standalone: канал — именованный пайп, а не stdio потомка (<c>--standalone</c>).</param>
/// <param name="PipeName">Имя пайпа (<c>--pipe</c>); null — <see cref="SupervisorPipeName.Default"/>.</param>
/// <param name="IdleTimeoutMinutes">Простой до выхода в минутах (<c>--idle-timeout</c>); null — 30.</param>
public sealed record SupervisorArguments(
    string? Root,
    string? HarnessExe,
    bool Standalone = false,
    string? PipeName = null,
    double? IdleTimeoutMinutes = null)
{
    public const string RootOption = "--root";

    public const string HarnessExeOption = "--harness-exe";

    public const string StandaloneOption = "--standalone";

    public const string PipeOption = "--pipe";

    public const string IdleTimeoutOption = "--idle-timeout";

    /// <summary>30 минут без подключённых клиентов и без живых сессий — выход с кодом 0.</summary>
    public const double DefaultIdleTimeoutMinutes = 30;

    /// <summary>Неизвестный ключ, ключ без значения, негодное имя пайпа или неположительный таймаут — ошибка запуска (код 2 покажет Program).</summary>
    public static SupervisorArguments Parse(string[] args)
    {
        string? root = null, harnessExe = null, pipeName = null;
        double? idleTimeout = null;
        var standalone = false;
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
                case StandaloneOption:
                    standalone = true;
                    break;
                case PipeOption when value is not null:
                    if (!SupervisorPipeName.IsValid(value))
                    {
                        throw new ArgumentException($"Недопустимое имя пайпа: {value}", nameof(args));
                    }

                    pipeName = value;
                    i++;
                    break;
                case IdleTimeoutOption when value is not null && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var minutes) && minutes > 0:
                    idleTimeout = minutes;
                    i++;
                    break;
                default:
                    throw new ArgumentException($"Неизвестный аргумент или нет значения: {args[i]}", nameof(args));
            }
        }

        return new SupervisorArguments(root, harnessExe, standalone, pipeName, idleTimeout);
    }

    /// <summary>Имя пайпа standalone-режима: <c>--pipe</c>, иначе <c>RHARNESS_PIPE</c>, иначе один на пользователя.</summary>
    public string EffectivePipeName => SupervisorPipeName.Resolve(PipeName);

    /// <summary>Простой до выхода в standalone-режиме.</summary>
    public TimeSpan IdleTimeout => TimeSpan.FromMinutes(IdleTimeoutMinutes ?? DefaultIdleTimeoutMinutes);
}
