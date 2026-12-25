using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude;

/// <summary>
/// Аргументы машинного режима Claude Code (docs/protocol.md, раздел 8): базовые аргументы спеки (для npm-установки —
/// путь к cli.js), затем <c>-p</c> и флаги stream-json. Сверено с CLI 2.1.229 (<c>claude --help</c> и живые пробы).
/// </summary>
public static class ClaudeCommandLine
{
    /// <summary>
    /// <c>--include-partial-messages</c> включает посимвольный стриминг (<c>stream_event</c>): без него текст
    /// приходит целыми блоками, и «ответ застримился» из цели сборки 1 не получается.
    /// </summary>
    public static IReadOnlyList<string> Build(IReadOnlyList<string> baseArguments, RunSpec spec, bool streamPartialMessages)
    {
        List<string> args = new(baseArguments.Count + 12);
        args.AddRange(baseArguments);
        args.Add("-p");
        args.Add("--input-format");
        args.Add("stream-json");
        args.Add("--output-format");
        args.Add("stream-json");
        args.Add("--verbose");
        if (streamPartialMessages)
        {
            args.Add("--include-partial-messages");
        }

        args.Add("--permission-prompt-tool");
        args.Add("stdio");
        if (spec.Model is not null)
        {
            args.Add("--model");
            args.Add(spec.Model);
        }

        if (spec.PermissionMode is { } mode)
        {
            args.Add("--permission-mode");
            args.Add(PermissionModeName(mode));
        }

        if (spec.ResumeId is { } resumeId)
        {
            args.Add("--resume");
            args.Add(resumeId);
        }

        return args;
    }

    /// <summary>Имена <c>--permission-mode</c> как в CLI; <c>default</c> в списке choices помощи не показан, но принимается.</summary>
    public static string PermissionModeName(PermissionMode mode) => mode switch
    {
        PermissionMode.AcceptEdits => "acceptEdits",
        PermissionMode.Plan => "plan",
        PermissionMode.BypassPermissions => "bypassPermissions",
        _ => "default",
    };
}
