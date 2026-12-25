using Rharness.Protocol;

namespace Rharness.Adapters;

/// <summary>
/// Данные init-сообщения харнеса — то, чем супервизор отвечает на <c>session/start</c>
/// (docs/protocol.md, раздел 3: модель, права и capabilities известны сразу после init).
/// </summary>
/// <param name="Model">Модель, как её называет харнес (строка для чипа и для <c>model</c> результата).</param>
/// <param name="PermissionMode">Режим прав, в котором харнес реально стартовал (из init, а не из спеки).</param>
/// <param name="Cwd">Рабочая папка, в которой харнес себя видит.</param>
/// <param name="HarnessSessionId">Id сессии самого харнеса (у Claude Code — UUID); для resume, не в канале сборки 1.</param>
/// <param name="Version">Версия харнеса, которую он сам сообщил (<c>claude_code_version</c>); пусто, если не сообщил.</param>
/// <param name="ProtocolCapabilities">Имена поведений протокола, которые реализует эта версия харнеса
/// (например <c>interrupt_receipt_v1</c>) — сырой список для пробы возможностей при старте (АДР-001).</param>
public sealed record HarnessInit(
    string Model,
    PermissionMode PermissionMode,
    string Cwd,
    string HarnessSessionId,
    string Version,
    IReadOnlyList<string> ProtocolCapabilities);

/// <summary>Запущенная сессия харнеса: init и нормализованный поток событий до <c>sessionEnd</c> включительно.</summary>
/// <param name="Init">Завершится после init-сообщения харнеса; упадёт <see cref="HarnessStartException"/>,
/// если процесс умер раньше. Таймаут ожидания — на стороне супервизора (<c>HANDSHAKE_TIMEOUT</c>). Внимание:
/// Claude Code присылает init только с началом первого хода — без промпта в спеке ждать его бессмысленно.</param>
/// <param name="Events">События с <c>seq</c> по возрастанию без пропусков; перечисление заканчивается после
/// <c>sessionEnd</c>. Буферизуется с момента запуска — можно сначала дождаться init, потом читать.</param>
public sealed record HarnessRun(Task<HarnessInit> Init, IAsyncEnumerable<SessionEvent> Events);
