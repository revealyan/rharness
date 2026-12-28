using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Эскиз картинки: байты → <see cref="Bitmap"/> (один раз, при появлении DataContext), клик — окно полного размера
/// (<see cref="ImageViewerWindow"/>, владелец — окно, где лежит эскиз). Без данных — заглушка.
/// </summary>
public partial class ThumbnailView : UserControl
{
    private MemoryStream? _stream;

    public ThumbnailView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Apply();
        DetachedFromVisualTree += (_, _) =>
        {
            if (Parent is null)
            {
                Preview.Source = null;
                _stream?.Dispose();
                _stream = null;
            }
        };
    }

    private void Apply()
    {
        if (DataContext is not TranscriptImageItem { Data: { } data } item)
        {
            return;
        }

        _stream?.Dispose();
        _stream = new MemoryStream(data);
        Preview.Source = new Bitmap(_stream);
        ToolTip.SetTip(this, "Открыть в полный размер: " + item.Name + " · " + item.SizeText + " (Esc — закрыть)");
    }

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is TranscriptImageItem item)
        {
            ImageViewerWindow.Open(item, TopLevel.GetTopLevel(this) as Window);
        }
    }
}
