using System.Text.Json;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Вложения и Esc-возврат (features 1.17–1.19, R0.4). Данные картинок (base64) каналом в транскрипт не попадают — в
/// <c>userMessage</c> только имена; композер помнит их здесь (<see cref="AttachmentData"/>, имя → base64, на жизнь
/// сессии), чтобы рисовать эскизы у реплики. Для старых и импортированных сессий данных нет — заглушка «файл».
/// <c>session/userMessageReturned</c>: реплика, стоявшая в очереди супервизора, не ушла харнесу (Esc) — снимается из
/// транскрипта, текст и чипы возвращаются в композер, тост — через <see cref="MessageReturned"/>.
/// </summary>
public sealed partial class SessionViewModel
{
    private readonly Dictionary<string, string> _attachmentData = new(StringComparer.Ordinal);

    /// <summary>Реплика вернулась по Esc (не успела уйти харнесу) — оболочка показывает тост.</summary>
    public event Action<SessionViewModel>? MessageReturned;

    /// <summary>Байты вложения по имени (для эскиза); null — данных нет.</summary>
    public byte[]? AttachmentData(string name) =>
        _attachmentData.TryGetValue(name, out var base64) ? AttachmentFiles.Decode(base64) : null;

    /// <summary>Реплика с эскизами: <paramref name="isQueued"/> — отправлена во время хода (ждёт в очереди супервизора).</summary>
    private UserMessageItem NewUserMessage(string text, DateTime at, IReadOnlyList<AttachmentInfo>? attachments, bool isQueued = false)
    {
        var item = new UserMessageItem(text, at, attachments, AttachmentData) { IsQueued = isQueued };
        return item;
    }

    private void RememberAttachments(IEnumerable<Attachment>? attachments)
    {
        foreach (var attachment in attachments ?? [])
        {
            if (attachment.DataBase64 is { } data)
            {
                _attachmentData[attachment.Name] = data;
            }
        }
    }

    /// <summary>
    /// <c>session/userMessageReturned</c>: в потоке UI. Ищем ждущую эха реплику с тем же текстом (первую по порядку —
    /// уведомления приходят по порядку постановки), снимаем её и возвращаем текст и вложения в композер. Если композер
    /// не пуст (человек уже печатает) — возвращённый текст ставим перед ним.
    /// </summary>
    public void OnUserMessageReturned(UserMessageReturnedNotification notification)
    {
        var pending = _pendingUser.FirstOrDefault(item => item.Text == notification.Text);
        if (pending is null)
        {
            return; // не наша или уже ушла (эхо пришло раньше уведомления) — ничего не возвращаем
        }

        var queue = new Queue<UserMessageItem>(_pendingUser.Where(item => !ReferenceEquals(item, pending)));
        _pendingUser.Clear();
        foreach (var item in queue)
        {
            _pendingUser.Enqueue(item);
        }

        Transcript.Remove(pending);
        if (notification.Attachments is { Length: > 0 } returned)
        {
            var items = returned
                .Select(info => new AttachmentItemViewModel(new Attachment(info.Name, info.Mime, info.SizeBytes, _attachmentData.GetValueOrDefault(info.Name), info.Path)))
                .ToList();
            Composer.Restore(items);
        }

        Composer.Text = Composer.Text.Length == 0 ? notification.Text : notification.Text + Environment.NewLine + Composer.Text;
        MessageReturned?.Invoke(this);
    }

    /// <summary>Ошибка отправки -32602 <c>field: attachments</c> — по-русски; прочее — <see cref="ErrorText.Describe"/>.</summary>
    private static string DescribeSendError(Exception error) =>
        error is RpcException rpc && rpc.Is(RpcErrorCode.InvalidParams) && String(rpc.Details, "field") == "attachments"
            ? ComposerViewModel.DescribeAttachmentError(String(rpc.Details, "reason"), String(rpc.Details, "name"))
            : ErrorText.Describe(error);

    private static string? String(JsonElement? data, string property) =>
        data is { ValueKind: JsonValueKind.Object } element && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
