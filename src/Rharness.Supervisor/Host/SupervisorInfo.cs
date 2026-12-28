using Rharness.Protocol;

namespace Rharness.Supervisor.Host;

/// <summary>Что супервизор говорит о себе в handshake (docs/protocol.md, раздел 2): версия, кодирование, возможности уровня протокола.</summary>
public static class SupervisorInfo
{
    /// <summary>Семвер <c>rharness-supervisor</c>; константа, пока нет версий сборки.</summary>
    public const string Version = "0.6.0";

    /// <summary>Кодирование канала — пока только json (АДР-003).</summary>
    public const string WireEncoding = "json";

    /// <summary>
    /// Возможности супервизора уровня протокола — ровно список раздела 2. Возможности харнеса — не здесь:
    /// в <c>harnesses/status</c> и результате <c>session/start</c>.
    /// </summary>
    public static readonly string[] Capabilities =
    [
        "harnesses.install", "accounts.login", "env.detect", "approval.interactive",
        "accounts.apiKey", // R0.8a: accounts/create|update|delete|models по ключу провайдера
        "defaults", // R0.8a: defaults/get|set — база харнеса
        "supervisor.lifecycle", // R0.8c: supervisor/status|shutdown|restart|logs/tail
        "storage.admin", // R0.8c: storage/stats|prune|export|vacuum|clear
        "accounts.usage", // R0.8c: accounts/usage + уведомление accounts/usageChanged
        "remote.control", // R0.10a: remote/status|enable|disable|revoke — прямой доступ по LAN / Tailscale
        "session.handoff", // R0.5c: session/handoff (перенос саммари) + уведомление session/renamed (имя от модели, rename)
    ];

    /// <summary>Результат <c>initialize</c> — один и тот же на все повторные вызовы (идемпотентность).</summary>
    public static InitializeResult Handshake() => new(ProtocolInfo.Version, Version, WireEncoding, Capabilities);
}
