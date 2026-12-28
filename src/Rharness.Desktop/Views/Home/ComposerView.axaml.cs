using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

public partial class ComposerView : UserControl
{
    private ComposerRow? _row;

    public ComposerView()
    {
        InitializeComponent();
        // Туннельная фаза: класс-обработчик TextBox вставляет перевод строки по Enter раньше экземплярных обработчиков
        Input.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        Input.AddHandler(KeyDownEvent, OnPasteKey, RoutingStrategies.Tunnel);
        AttachButton.Click += async (_, _) => await PickFilesAsync();
        DataContextChanged += (_, _) => AttachRow();
        DetachedFromVisualTree += (_, _) => DetachRow();
        AttachedToVisualTree += (_, _) => AttachRow();
    }

    /// <summary>Enter — отправить (Shift+Enter — новая строка); поле многострочное, поэтому перехватываем клавишу здесь (feature 5.2).</summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return && (e.KeyModifiers & KeyModifiers.Shift) == 0
            && DataContext is SessionViewModel { SendCommand: { CanExecute: true } send })
        {
            e.Handled = true;
            _ = send.ExecuteAsync();
        }
    }

    /// <summary>
    /// Ctrl+V с картинкой в буфере (features 1.17): текст пусть вставляет TextBox, а картинку (если текста нет) — чипом
    /// <c>image.png</c>. Проверка буфера асинхронная, клавишу не перехватываем.
    /// </summary>
    private void OnPasteKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.V && (e.KeyModifiers & KeyModifiers.Control) != 0 && DataContext is SessionViewModel)
        {
            _ = PasteImageAsync();
        }
    }

    private async Task PasteImageAsync()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard || DataContext is not SessionViewModel session)
        {
            return;
        }

        try
        {
            if (await clipboard.TryGetDataAsync() is not { } data)
            {
                return;
            }

            var text = await data.TryGetTextAsync();
            if (!string.IsNullOrEmpty(text))
            {
                return; // в буфере текст — TextBox вставит его сам
            }

            if (await data.TryGetBitmapAsync() is not { } bitmap)
            {
                return;
            }

            using (bitmap)
            await using (var png = new MemoryStream())
            {
                bitmap.Save(png);
                var index = session.Composer.Attachments.Count(item => item.Name.StartsWith("image", StringComparison.Ordinal));
                Add(AttachmentFiles.FromPng(png.ToArray(), index));
            }
        }
        catch (Exception error)
        {
            if (DataContext is SessionViewModel owner)
            {
                owner.Composer.Error = "Не получилось вставить картинку: " + error.Message;
            }
        }
    }

    /// <summary>Скрепка: системный диалог файлов (несколько), каждый — чипом; отмену молча.</summary>
    private async Task PickFilesAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } provider)
        {
            return;
        }

        IReadOnlyList<IStorageFile> files;
        try
        {
            files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Прикрепить файлы",
                AllowMultiple = true,
            });
        }
        catch (Exception)
        {
            return; // диалог не удался открыть (headless, без окна) — не ошибка композера
        }

        await AddFilesAsync(files.Select(file => file.TryGetLocalPath()).OfType<string>());
    }

    /// <summary>Файлы по путям (пикер, drag&drop) — чипами; ошибка чтения / лимита — красной строкой.</summary>
    public async Task AddFilesAsync(IEnumerable<string> paths)
    {
        if (DataContext is not SessionViewModel session)
        {
            return;
        }

        foreach (var path in paths)
        {
            var (attachment, error) = await AttachmentFiles.FromFileAsync(path);
            Add(attachment is null ? (null, error) : (attachment, null));
        }
    }

    private void Add((Rharness.Protocol.Attachment? Attachment, string? Error) result)
    {
        if (DataContext is not SessionViewModel session)
        {
            return;
        }

        if (result.Attachment is { } attachment)
        {
            session.Composer.TryAdd(attachment);
        }
        else if (result.Error is { } error)
        {
            session.Composer.Error = error;
        }
    }

    /// <summary>Файлы на карточку: разрешаем копирование, всё остальное — нет.</summary>
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetFiles() is not { } files)
        {
            return;
        }

        _ = AddFilesAsync(files.Select(file => file.TryGetLocalPath()).OfType<string>());
    }

    /// <summary>Ряд чипов: DataContext панели — ComposerRow над Composer сессии (видимые / под «⋯»); вне дерева — отписка от чипов.</summary>
    private void AttachRow()
    {
        if (!this.IsAttachedToVisualTree() || DataContext is not SessionViewModel session)
        {
            DetachRow();
            return;
        }

        if (_row is { } row && !ReferenceEquals(row.Composer, session.Composer))
        {
            DetachRow();
        }

        if (_row is null)
        {
            _row = new ComposerRow(session);
            ChipsRow.DataContext = _row;
        }
    }

    private void DetachRow()
    {
        if (_row is { } row)
        {
            ChipsRow.DataContext = null;
            _row = null;
            row.Dispose();
        }
    }
}
