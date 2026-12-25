using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
