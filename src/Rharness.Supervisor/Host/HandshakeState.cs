namespace Rharness.Supervisor.Host;

/// <summary>
/// Состояние handshake (docs/protocol.md, раздел 2): до <c>initialize</c> всё, кроме него, — NOT_INITIALIZED;
/// несовпадение версии — терминально, после ответа канал закрывается (код выхода 3).
/// </summary>
public enum HandshakeState
{
    NotInitialized,
    Initialized,
    VersionMismatch,
}
