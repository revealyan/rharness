using Rharness.Protocol;

namespace Rharness.Adapters.Codex;

/// <summary>Политика Codex: <c>approvalPolicy</c> (когда спрашивать) и <c>sandbox</c> (что можно технически).</summary>
internal sealed record CodexPolicy(string ApprovalPolicy, string Sandbox);

/// <summary>
/// Наш <see cref="PermissionMode"/> ↔ Codex <c>approvalPolicy</c> + <c>sandbox</c> (АДР-007). У Codex режим прав
/// разделён на два поля, у нас один чип — переводим по смыслу чипа (docs/references-2/claude-code-input-chat.md, §8):
/// <list type="bullet">
/// <item><c>default</c> → <c>untrusted</c> + <c>read-only</c>: спрашивать перед правками и командами («Always ask» из примера конфига Codex);</item>
/// <item><c>acceptEdits</c> → <c>on-request</c> + <c>workspace-write</c>: пресет «Auto» — правки в рабочей папке без вопросов, наружу и в сеть — с вопросом;</item>
/// <item><c>plan</c> → <c>on-request</c> + <c>read-only</c>: читать и запускать безопасные команды свободно, правка — только с вопроса (человек отказывает — получает план);</item>
/// <item><c>bypassPermissions</c> → <c>never</c> + <c>danger-full-access</c>.</item>
/// </list>
/// Обратно — по ответу <c>thread/start</c>: та же пара полей, иначе — <c>default</c>.
/// </summary>
internal static class CodexPermissionMode
{
    public static CodexPolicy ToCodex(PermissionMode? mode) => mode switch
    {
        PermissionMode.AcceptEdits => new(CodexProtocol.OnRequest, CodexProtocol.SandboxWorkspaceWrite),
        PermissionMode.Plan => new(CodexProtocol.OnRequest, CodexProtocol.SandboxReadOnly),
        PermissionMode.BypassPermissions => new(CodexProtocol.Never, CodexProtocol.SandboxDangerFullAccess),
        _ => new(CodexProtocol.Untrusted, CodexProtocol.SandboxReadOnly), // null — тоже default (docs/protocol.md, раздел 3)
    };

    /// <param name="approvalPolicy">Из ответа thread/start (<c>approvalPolicy</c>).</param>
    /// <param name="sandboxType">Тип политики песочницы из ответа (<c>sandbox.type</c>: readOnly · workspaceWrite · dangerFullAccess).</param>
    public static PermissionMode FromCodex(string? approvalPolicy, string? sandboxType)
    {
        if (approvalPolicy == CodexProtocol.Never)
        {
            return PermissionMode.BypassPermissions;
        }

        if (approvalPolicy == CodexProtocol.Untrusted)
        {
            return PermissionMode.Default;
        }

        // on-request / unlessTrusted / granular: смотрим песочницу — только чтение значит «план», запись — «принимать правки»
        return sandboxType == CodexProtocol.PolicyReadOnly ? PermissionMode.Plan : PermissionMode.AcceptEdits;
    }
}
