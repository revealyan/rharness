using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Окно «в полный размер»: <see cref="Open"/> из эскиза; Esc или клик — закрыть. <see cref="LastOpened"/> — последнее открытое
/// окно (headless-тесты ищут его содержимое); закрывшееся окно оттуда убирает себя.
/// </summary>
public partial class ImageViewerWindow : Window
{
    private MemoryStream? _stream;

    public ImageViewerWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Apply();
        Closed += (_, _) =>
        {
            if (ReferenceEquals(LastOpened, this))
            {
                LastOpened = null;
            }

            Full.Source = null;
            _stream?.Dispose();
        };
    }

    /// <summary>Последнее открытое окно просмотра — для тестов.</summary>
    public static ImageViewerWindow? LastOpened { get; private set; }

    /// <summary>Показать картинку в полном размере поверх окна-владельца (или без владельца).</summary>
    public static ImageViewerWindow Open(TranscriptImageItem item, Window? owner)
    {
        var window = new ImageViewerWindow { DataContext = item };
        LastOpened = window;
        if (owner is { } parent)
        {
            window.Show(parent);
        }
        else
        {
            window.Show();
        }

        return window;
    }

    /// <summary>Битмап полного размера — тесты сверяют размеры.</summary>
    public Bitmap? Image => Full.Source as Bitmap;

    private void Apply()
    {
        if (DataContext is not TranscriptImageItem { Data: { } data })
        {
            return;
        }

        _stream?.Dispose();
        _stream = new MemoryStream(data);
        var bitmap = new Bitmap(_stream);
        Full.Source = bitmap;
        // маленькую картинку (иконка, 320×200) не растягиваем до 1360×820 — окно по естественному размеру (находка живой проверки);
        // большую Uniform вписывает в те же пределы
        Full.MaxWidth = Math.Min(FullMaxWidth, bitmap.PixelSize.Width);
        Full.MaxHeight = Math.Min(FullMaxHeight, bitmap.PixelSize.Height);
    }

    private const double FullMaxWidth = 1360;

    private const double FullMaxHeight = 820;

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void OnTapped(object? sender, TappedEventArgs e) => Close();
}
