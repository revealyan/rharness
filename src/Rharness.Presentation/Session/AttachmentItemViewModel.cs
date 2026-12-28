using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Чип вложения над полем композера (features 1.17, R0.4): имя, размер, вид (картинка / файл) и «✕». Данные
/// (<see cref="DataBase64"/>) лежат здесь же, пока сообщение не ушло; после отправки они переходят в хранилище сессии
/// (<see cref="SessionViewModel.AttachmentData"/>) — для эскизов в транскрипте. <see cref="RemoveCommand"/> — «✕»:
/// удаляет из композера, которому чип принадлежит (<see cref="Bind"/>).
/// </summary>
public sealed class AttachmentItemViewModel : ViewModelBase
{
    private Action<AttachmentItemViewModel>? _remove;

    public AttachmentItemViewModel(Attachment attachment)
    {
        Name = attachment.Name;
        Mime = attachment.Mime;
        SizeBytes = attachment.SizeBytes;
        DataBase64 = attachment.DataBase64 ?? string.Empty;
        Path = attachment.Path;
        RemoveCommand = new RharnessCommand(() =>
        {
            _remove?.Invoke(this);
            return Task.CompletedTask;
        }, () => _remove is not null);
    }

    public string Name { get; }

    public string Mime { get; }

    public long SizeBytes { get; }

    /// <summary>Содержимое base64 — уходит в <c>sendMessage</c>; в транскрипт не попадает.</summary>
    public string DataBase64 { get; }

    /// <summary>Откуда файл; null — вставка из буфера.</summary>
    public string? Path { get; }

    /// <summary>«✕» — убрать из композера.</summary>
    public RharnessCommand RemoveCommand { get; }

    /// <summary>Картинка (png/jpeg/gif/webp) — харнесу уйдёт content-блоком image, в транскрипте будет эскиз.</summary>
    public bool IsImage => AttachmentFiles.IsImage(Mime);

    /// <summary>«картинка» · «файл» — подпись чипа.</summary>
    public string KindText => IsImage ? "картинка" : "файл";

    /// <summary>«121 КБ».</summary>
    public string SizeText => Formatting.Bytes(SizeBytes);

    /// <summary>Привязать к композеру: «✕» удаляет чип из его списка.</summary>
    internal void Bind(ComposerViewModel composer)
    {
        _remove = composer.Remove;
        RemoveCommand.RaiseCanExecuteChanged();
    }

    /// <summary>Тот же файл как вложение канала.</summary>
    public Attachment ToAttachment() => new(Name, Mime, SizeBytes, DataBase64, Path);
}
