namespace Rharness.Protocol;

/// <summary><c>params</c> запроса <c>initialize</c> — первое сообщение оболочки (docs/protocol.md, раздел 2).</summary>
/// <param name="ProtocolVersion">Версия протокола, <see cref="ProtocolInfo.Version"/>; несовпадение → -32001.</param>
/// <param name="ClientInfo">Имя и версия оболочки — только для лога супервизора.</param>
public sealed record InitializeParams(string ProtocolVersion, ClientInfo ClientInfo);

/// <summary><c>clientInfo</c> в <see cref="InitializeParams"/>.</summary>
public sealed record ClientInfo(string Name, string Version);

/// <summary><c>result</c> ответа на <c>initialize</c>.</summary>
/// <param name="ProtocolVersion">Версия протокола, с которой согласован канал.</param>
/// <param name="SupervisorVersion">Семвер <c>rharness-supervisor</c>.</param>
/// <param name="Encoding">Пока только "json" (АДР-003).</param>
/// <param name="Capabilities">Возможности супервизора уровня протокола (<c>harnesses.install</c>, <c>accounts.login</c>, <c>env.detect</c>, <c>approval.interactive</c>); возможности харнеса — не здесь.</param>
/// <param name="SupervisorName">R0.3: имя машины, на которой работает супервизор — таб «Машины» в сайдбаре (features 2.1); null — «Этот компьютер» (до удалённых супервизоров, R0.10).</param>
public sealed record InitializeResult(string ProtocolVersion, string SupervisorVersion, string Encoding, string[] Capabilities, string? SupervisorName = null);
