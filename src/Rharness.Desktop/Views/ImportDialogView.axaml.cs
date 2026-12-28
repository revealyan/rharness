using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Rharness.Presentation;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Views;

/// <summary>Диалог импорта: Esc — закрыть; двойной клик по строке — импортировать; при открытии — фокус в поиск.</summary>
public partial class ImportDialogView : UserControl
{
    private AppViewModel? _app;

    public ImportDialogView()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;
        DataContextChanged += (_, _) => Watch();
    }

    private void Watch()
    {
        if (_app is { } previous)
        {
            previous.PropertyChanged -= OnAppChanged;
        }

        _app = DataContext as AppViewModel;
        if (_app is { } app)
        {
            app.PropertyChanged += OnAppChanged;
            WatchDialog(app.Shell);
        }
    }

    private void OnAppChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppViewModel.Shell))
        {
            WatchDialog(_app?.Shell);
        }
    }

    private ShellViewModel? _shell;

    private void WatchDialog(ShellViewModel? shell)
    {
        if (_shell is { } previous)
        {
            previous.Import.PropertyChanged -= OnImportChanged;
        }

        _shell = shell;
        if (_shell is { } current)
        {
            current.Import.PropertyChanged += OnImportChanged;
        }
    }

    private void OnImportChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ImportDialogViewModel.IsOpen) && _shell?.Import.IsOpen == true)
        {
            SearchBox.Focus(); // диалог открылся — сразу можно искать
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _shell?.Import.IsOpen == true)
        {
            e.Handled = true;
            _shell.Import.Close();
        }
    }

    private void OnDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (_shell?.Import.ImportCommand.CanExecute == true)
        {
            _ = _shell.Import.ImportCommand.ExecuteAsync();
        }
    }
}

/// <summary>Уже импортированная строка — тусклая (0.55), иначе 1.</summary>
public sealed class ForeignImportedToOpacity : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? 0.55 : 1.0;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
