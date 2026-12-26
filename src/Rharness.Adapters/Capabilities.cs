namespace Rharness.Adapters;

/// <summary>
/// Что умеет харнес в машинном режиме (docs/protocol.md, раздел 4, колонка cap): без имени в <c>capabilities</c>
/// сессии событие с этой меткой не приходит, оболочка его не рисует. Имена — те, что уходят в
/// <c>capabilities</c> результата <c>session/start</c>.
/// </summary>
public sealed record Capabilities(
    bool Thinking = false,
    bool Usage = false,
    bool FileEdit = false,
    bool Command = false,
    bool Approval = false,
    bool Interrupt = false,
    bool Resume = false,
    bool SlashCommands = false)
{
    public const string ThinkingCap = "thinking";
    public const string UsageCap = "usage";
    public const string FileEditCap = "fileEdit";
    public const string CommandCap = "command";
    public const string ApprovalCap = "approval";
    public const string InterruptCap = "interrupt";
    public const string ResumeCap = "resume";
    public const string SlashCommandsCap = "slashCommands";

    /// <summary>Ничего не умеет — точка отсчёта пробы возможностей (АДР-001: дрейф флагов между версиями).</summary>
    public static readonly Capabilities None = new();

    /// <summary>Имена включённых возможностей в порядке таблицы раздела 4.</summary>
    public string[] Names()
    {
        List<string> names = new(6);
        if (Thinking)
        {
            names.Add(ThinkingCap);
        }

        if (Usage)
        {
            names.Add(UsageCap);
        }

        if (FileEdit)
        {
            names.Add(FileEditCap);
        }

        if (Command)
        {
            names.Add(CommandCap);
        }

        if (Approval)
        {
            names.Add(ApprovalCap);
        }

        if (Interrupt)
        {
            names.Add(InterruptCap);
        }

        if (Resume)
        {
            names.Add(ResumeCap); // R0.5: не событие, а умение продолжить сессию (--resume)
        }

        if (SlashCommands)
        {
            names.Add(SlashCommandsCap); // R0.6: slash-команды из stdin исполняются самим CLI (session/command)
        }

        return names.ToArray();
    }
}
