using Rharness.Protocol;

namespace Rharness.Adapters;

/// <summary>
/// Сообщение человека для харнеса (R0.4): текст и вложения — один <see cref="IHarnessAdapter.SendMessageAsync"/> → один ход.
/// Адаптер сам решает, как харнесу передать вложения (Claude Code: content-блоки <c>image</c> и текстовые блоки);
/// что харнес не примет, отвергает <see cref="IHarnessAdapter.CheckAttachments"/> до начала хода.
/// </summary>
/// <param name="Text">Текст реплики; с вложениями может быть пустым (картинка без подписи).</param>
/// <param name="Attachments">Вложения с данными (base64); null или пусто — только текст.</param>
public sealed record UserInput(string Text, IReadOnlyList<Attachment>? Attachments = null)
{
    public bool HasAttachments => Attachments is { Count: > 0 };
}

/// <summary>
/// Вложение харнес не примет (например, бинарный файл, который не картинка): супервизор превращает её в
/// -32602 <c>{field: "attachments", reason: <see cref="Reason"/>, name}</c> (docs/protocol.md, раздел 3).
/// </summary>
public sealed class HarnessAttachmentException(string reason, string name, string? detail = null)
    : Exception($"вложение не поддерживается харнесом: {name} ({reason}{(detail is null ? "" : ": " + detail)})")
{
    public const string Unsupported = "unsupportedAttachment";

    /// <summary>Недекодируемый base64 — данные повреждены по дороге.</summary>
    public const string InvalidData = "invalidData";

    /// <summary>Значение <c>reason</c> ошибки -32602: <see cref="Unsupported"/> · <see cref="InvalidData"/>.</summary>
    public string Reason { get; } = reason;

    /// <summary>Имя вложения, которого касается ошибка.</summary>
    public string Name { get; } = name;
}
