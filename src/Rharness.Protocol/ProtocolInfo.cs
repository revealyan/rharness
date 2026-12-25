namespace Rharness.Protocol;

/// <summary>Константы протокола канала «оболочка ↔ супервизор» (docs/protocol.md, разделы 1–2).</summary>
public static class ProtocolInfo
{
    /// <summary>Текущая версия протокола — значение <c>protocolVersion</c> в handshake <c>initialize</c>.</summary>
    public const string Version = "1";
}
