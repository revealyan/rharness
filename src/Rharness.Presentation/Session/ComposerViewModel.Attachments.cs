using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Вложения композера (features 1.17, R0.4): чипы над полем, лимиты канала проверяются до отправки (10 МБ файл,
/// 25 МБ суммарно — <see cref="AttachmentLimits"/>), ошибка — красной строкой <see cref="ComposerViewModel.Error"/>.
/// Что харнес не примет (бинарное не-картинка), скажет супервизор (-32602 <c>unsupportedAttachment</c>) — текст тоже в Error.
/// После отправки список пустеет; Esc-возврат (<see cref="Restore"/>) ставит чипы обратно вместе с текстом.
/// </summary>
public sealed partial class ComposerViewModel
{
    /// <summary>Чипы вложений в порядке добавления.</summary>
    public ObservableCollection<AttachmentItemViewModel> Attachments { get; } = [];

    public bool HasAttachments => Attachments.Count > 0;

    /// <summary>Состав вложений изменился — сессия пересчитывает CanExecute (CanSend теперь зависит и от них).</summary>
    public event Action<ComposerViewModel>? AttachmentsChanged;

    /// <summary>Вложения каналом — то, что уйдёт в <c>sendMessage</c> / <c>session/start</c>; пусто — null (поле не пишется).</summary>
    public IReadOnlyList<Attachment>? TakeAttachments() =>
        Attachments.Count == 0 ? null : Attachments.Select(item => item.ToAttachment()).ToArray();

    /// <summary>Добавить вложение; сверх лимита — отказ с текстом в <see cref="Error"/>, false.</summary>
    public bool TryAdd(Attachment attachment)
    {
        if (Check(attachment, Attachments.Select(item => item.ToAttachment()).ToArray()) is { } error)
        {
            Error = error;
            return false;
        }

        Error = null;
        Add(new AttachmentItemViewModel(attachment));
        return true;
    }

    /// <summary>Список файлов / картинок из буфера; каждое — по правилам <see cref="TryAdd"/>. true — хоть одно добавлено.</summary>
    public bool TryAddRange(IEnumerable<Attachment> attachments)
    {
        var added = false;
        foreach (var attachment in attachments)
        {
            added |= TryAdd(attachment);
        }

        return added;
    }

    internal void Remove(AttachmentItemViewModel item)
    {
        Attachments.Remove(item);
        Error = null;
    }

    private void Add(AttachmentItemViewModel item)
    {
        item.Bind(this);
        Attachments.Add(item);
    }

    /// <summary>Убрать все чипы (после отправки, при сбросе).</summary>
    public void ClearAttachments() => Attachments.Clear();

    /// <summary>Esc-возврат: чипы вернувшегося сообщения — в композер (данных в уведомлении нет, их хранит сессия).</summary>
    public void Restore(IEnumerable<AttachmentItemViewModel> items)
    {
        foreach (var item in items)
        {
            if (!Attachments.Any(existing => existing.Name == item.Name))
            {
                Add(item);
            }
        }
    }

    /// <summary>Лимиты канала: файл больше 10 МБ; суммарно с уже добавленными больше 25 МБ. null — в порядке.</summary>
    public static string? Check(Attachment candidate, IReadOnlyList<Attachment> existing)
    {
        if (candidate.SizeBytes > AttachmentLimits.MaxFileBytes)
        {
            return AttachmentFiles.TooLarge(candidate.Name, candidate.SizeBytes);
        }

        var total = existing.Sum(item => item.SizeBytes) + candidate.SizeBytes;
        return total > AttachmentLimits.MaxTotalBytes
            ? $"Вложения больше {Formatting.Bytes(AttachmentLimits.MaxTotalBytes)} суммарно — «{candidate.Name}» не прикреплён."
            : null;
    }

    /// <summary>Ошибка -32602 с <c>field: attachments</c> по-русски: слишком большое / харнес не примет / нет данных.</summary>
    public static string DescribeAttachmentError(string? reason, string? name)
    {
        var what = name is null ? string.Empty : $"«{name}» ";
        return reason switch
        {
            AttachmentLimits.TooLarge => $"Вложение {what}больше лимита канала (10 МБ файл, 25 МБ суммарно).",
            "unsupportedAttachment" => $"Харнес не примет {what}— картинки png/jpeg/gif/webp и текстовые файлы; бинарное не передать.",
            AttachmentLimits.MissingData => $"У вложения {what}нет данных — прикрепите заново.",
            "invalidData" => $"Данные вложения {what}повредились.",
            _ => $"Вложение {what}не принято.",
        };
    }

    private void WatchAttachments()
    {
        Attachments.CollectionChanged += (_, args) =>
        {
            if (args.Action == NotifyCollectionChangedAction.Add && Error is not null)
            {
                Error = null; // добавили после ошибки лимита — строка больше не про это
            }

            OnPropertyChanged(nameof(HasAttachments));
            AttachmentsChanged?.Invoke(this);
        };
    }
}
