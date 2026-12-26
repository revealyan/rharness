using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Sessions;

/// <summary>Что нужно для продолжения: id сессии харнеса (из init прошлой сессии), чьё имя наследуем и было ли оно ручным
/// (тогда и у продолжения имя не трогает автоматическое, R0.5c).</summary>
public sealed record Resume(string HarnessSessionId, string? Title, bool TitleManual = false);

/// <summary>
/// Продолжение сессии (features 7.2, R0.5): <c>session/start</c> с <c>resumeSessionId</c> = нашей закрытой или умершей
/// сессией. Проверки до резервирования слота: сессия известна хранилищу, у неё есть id харнеса (init был), харнес тот же
/// («перевод» в другой харнес — саммари, 7.3, не здесь), промпт обязателен.
/// </summary>
public sealed partial class SessionManager
{
    private Resume ResolveResume(string resumeSessionId, SessionStartParams parms)
    {
        SessionErrors.Require(resumeSessionId, "resumeSessionId");
        if (parms.Prompt is null)
        {
            // Claude Code 2.1.229 не присылает init без хода (проверено: 20 с тишины с открытым stdin) — продолжение без промпта
            // превратилось бы в HANDSHAKE_TIMEOUT; других харнесов с resume пока нет
            throw new RpcException(HostErrors.InvalidParams("prompt", "required with resumeSessionId"));
        }

        var parent = store.Find(resumeSessionId) ?? throw SessionErrors.SessionNotFound(resumeSessionId);
        if (parent.HarnessSessionId is null)
        {
            throw new RpcException(HostErrors.InvalidParams("resumeSessionId", "notResumable"));
        }

        if (!string.Equals(parent.Harness, parms.Harness, StringComparison.Ordinal))
        {
            throw SessionErrors.NotSupported("resume:" + parms.Harness);
        }

        return new Resume(parent.HarnessSessionId, parent.Title, parent.TitleManual);
    }
}
