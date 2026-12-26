using Rharness.Protocol;

namespace Rharness.Adapters;

/// <summary>
/// Нативный адаптер харнеса (АДР-001): запускает харнес в машинном режиме и превращает его сырой поток
/// в нормализованные события <see cref="SessionEvent"/>. Один экземпляр — одна сессия:
/// <see cref="StartAsync"/> вызывается один раз, освобождение убивает процесс харнеса вместе с деревом.
/// </summary>
public interface IHarnessAdapter : IAsyncDisposable
{
    /// <summary>Что этот харнес отдаёт в машинном режиме; уходит в <c>capabilities</c> результата <c>session/start</c>.</summary>
    Capabilities Capabilities { get; }

    /// <summary>
    /// Запускает процесс и начинает читать его поток. <see cref="HarnessRun.Init"/> завершится после init-сообщения
    /// харнеса либо упадёт <see cref="HarnessStartException"/>, если процесс умер, не представившись.
    /// </summary>
    /// <exception cref="NotSupportedException"><c>ResumeId</c> задан, а адаптер resume не умеет (супервизор проверяет
    /// по <see cref="Capabilities"/>.Resume до запуска и отвечает NOT_SUPPORTED, так что сюда это не доходит).</exception>
    Task<HarnessRun> StartAsync(RunSpec spec, CancellationToken ct);

    /// <summary>
    /// Проверить вложения до начала хода (R0.4): что этот харнес не примет — <see cref="HarnessAttachmentException"/>
    /// (супервизор → -32602 <c>{field: "attachments", reason, name}</c>). Без вложений — ничего не делает.
    /// </summary>
    void CheckAttachments(IReadOnlyList<Attachment>? attachments);

    /// <summary>Сообщение пользователя — новый ход харнеса (одно сообщение → один <c>turnEnd</c>); вложения — как их понимает харнес.</summary>
    Task SendMessageAsync(UserInput input, CancellationToken ct);

    /// <summary>Ответ на запрос прав: <paramref name="approvalId"/> — <c>approvalId</c> из события <c>approval</c>.</summary>
    Task RespondApprovalAsync(string approvalId, ApprovalDecision decision, CancellationToken ct);

    /// <summary>Прервать текущий ход; эффект виден событием <c>turnEnd</c> со <c>stopReason: interrupted</c>.</summary>
    Task InterruptAsync(CancellationToken ct);
}
