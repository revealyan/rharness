namespace Rharness.Protocol;

/// <summary>
/// Значения дискриминатора <c>kind</c> конверта события <c>session/event</c> (docs/protocol.md, раздел 4).
/// Те же строки — в <c>[JsonDerivedType]</c> наследников <see cref="SessionEvent"/>.
/// </summary>
public static class Kinds
{
    public const string UserMessage = "userMessage";
    public const string TextDelta = "textDelta";
    public const string ThinkingDelta = "thinkingDelta";
    public const string ThinkingEnd = "thinkingEnd";
    public const string ToolStart = "toolStart";
    public const string ToolEnd = "toolEnd";
    public const string FileEdit = "fileEdit";
    public const string Command = "command";
    public const string Approval = "approval";
    public const string Usage = "usage";
    public const string Error = "error";
    public const string TurnEnd = "turnEnd";
    public const string CompactBoundary = "compactBoundary";
    public const string ProcessState = "processState";
    public const string SessionEnd = "sessionEnd";
}
