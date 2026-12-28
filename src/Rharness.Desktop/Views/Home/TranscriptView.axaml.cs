using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Threading;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Транскрипт: держит низ, пока пользователь там (новый элемент или растущий стриминг текста — доехать вниз); как только
/// пользователь ушёл вверх — не дёргать прокрутку. Состояние — по ScrollChanged: смещение от пользователя/раскладки
/// пересчитывает «внизу ли», рост контента при «внизу» — скроллит.
/// </summary>
public partial class TranscriptView : UserControl
{
    private const double Threshold = 24; // px от низа, которые считаем «внизу»
    private INotifyCollectionChanged? _transcript;
    private bool _stick = true;

    public TranscriptView()
    {
        InitializeComponent();
        DataTemplates.AddRange(new TranscriptTemplatesAttachments().Values.OfType<IDataTemplate>()); // R0.4: реплика и ответ с вложениями
        DataContextChanged += (_, _) => Watch();
    }

    /// <summary>Подписка на коллекцию транскрипта текущей сессии; при открытии — сразу вниз.</summary>
    private void Watch()
    {
        if (_transcript is { } previous)
        {
            previous.CollectionChanged -= OnTranscriptChanged;
        }

        _transcript = null;
        if (DataContext is SessionViewModel { Transcript: { } items })
        {
            items.CollectionChanged += OnTranscriptChanged;
            _transcript = items;
            _stick = true;
            ScrollToEnd();
        }
    }

    private void OnTranscriptChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && _stick)
        {
            ScrollToEnd();
        }
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.OffsetDelta.Y != 0 || e.ViewportDelta.Y != 0)
        {
            _stick = Scroll.Extent.Height - Scroll.Offset.Y - Scroll.Viewport.Height <= Threshold;
            return;
        }

        if (_stick && e.ExtentDelta.Y > 0)
        {
            ScrollToEnd(); // контекст вырос (стриминг) — остаёмся внизу
        }
    }

    private void ScrollToEnd() => Dispatcher.UIThread.Post(() =>
    {
        UpdateLayout();
        Scroll.ScrollToEnd();
    }, DispatcherPriority.Background);
}
