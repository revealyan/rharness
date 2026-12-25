using System.Text.Json.Serialization;

namespace Rharness.Protocol;

/// <summary>Кусок ответа агента; супервизор может склеивать дельты до ~30 мс.</summary>
public sealed record TextDeltaEvent(string SessionId, long Seq, DateTime At, string Text) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    [JsonIgnore]
    public override string Kind => Kinds.TextDelta;
}

/// <summary>Кусок размышления; cap <c>thinking</c>. «Свёрнуто/развёрнуто» — состояние оболочки, в протоколе его нет.</summary>
public sealed record ThinkingDeltaEvent(string SessionId, long Seq, DateTime At, string Text) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    [JsonIgnore]
    public override string Kind => Kinds.ThinkingDelta;
}

/// <summary>Размышление закончилось («Размышление · 8 с»); cap <c>thinking</c>.</summary>
public sealed record ThinkingEndEvent(string SessionId, long Seq, DateTime At, int DurationMs) : SessionEvent(SessionId, Seq, At)
{
    /// <inheritdoc />
    [JsonIgnore]
    public override string Kind => Kinds.ThinkingEnd;
}
