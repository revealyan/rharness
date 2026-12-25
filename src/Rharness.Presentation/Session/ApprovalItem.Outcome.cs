using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>Текст исхода карточки прав — для строки под кнопками (features 5.3).</summary>
public sealed partial class ApprovalItem
{
    /// <summary>«Ждёт решения» · «Разрешено» · «Разрешено до конца сессии» · «Отклонено» · «Просрочено → отказано» · «Прервено».</summary>
    public string OutcomeText
    {
        get
        {
            if (Status == ApprovalStatus.Pending)
            {
                return IsAnswered ? "Ответ отправлен" : "Ждёт решения";
            }

            if (Error is { } error)
            {
                return error;
            }

            if (Decision is { } decision)
            {
                return decision switch
                {
                    ApprovalDecision.Allow => "Разрешено",
                    ApprovalDecision.Deny => "Отклонено",
                    ApprovalDecision.AllowForSession => "Разрешено до конца сессии",
                    ApprovalDecision.AllowAlways => "Разрешено всегда",
                    _ => "Закрыто",
                };
            }

            return Reason switch
            {
                ApprovalReason.Timeout => "Просрочено → отказано",
                ApprovalReason.Policy => "Отказано политикой",
                ApprovalReason.Interrupted => "Прервено",
                _ => "Закрыто",
            };
        }
    }
}
