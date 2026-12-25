using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

public partial class ComposerView : UserControl
{
    private INotifyPropertyChanged? _project;

    public ComposerView()
    {
        InitializeComponent();
        // Туннельная фаза: класс-обработчик TextBox вставляет перевод строки по Enter раньше экземплярных обработчиков
        Input.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) => WatchProject();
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
    /// Обход Presentation: CanSend черновика зависит от проекта, но SendCommand пересчитывается только по Composer.TextChanged.
    /// Смена пути в чипе «Проект» — тоже дергаем CanExecuteChanged (в потоке UI, поле чипа меняет Value там же).
    /// </summary>
    private void WatchProject()
    {
        if (_project is { } previous)
        {
            previous.PropertyChanged -= OnProjectChanged;
        }

        _project = null;
        if (DataContext is SessionViewModel { Composer.Project: var project })
        {
            project.PropertyChanged += OnProjectChanged;
            _project = project;
        }
    }

    private void OnProjectChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TextChipViewModel.ValueText) && DataContext is SessionViewModel session)
        {
            session.SendCommand.RaiseCanExecuteChanged();
        }
    }
}
