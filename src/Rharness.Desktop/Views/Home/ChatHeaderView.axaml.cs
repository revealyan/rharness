using Avalonia.Controls;
using Avalonia.Input;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Шапка чата: правка имени сессии (features 2.7, R0.3) — когда <see cref="SessionViewModel.IsRenaming"/> открывается, поле
/// получает фокус с выделенным текущим именем; Enter — <see cref="SessionViewModel.RenameCommand"/>, Esc — <see cref="SessionViewModel.CancelRenameCommand"/>.
/// </summary>
public partial class ChatHeaderView : UserControl
{
    private SessionViewModel? _session;

    public ChatHeaderView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
    }

    private void Attach()
    {
        if (_session is { } previous)
        {
            previous.PropertyChanged -= OnSessionChanged;
        }

        _session = DataContext as SessionViewModel;
        if (_session is { } session)
        {
            session.PropertyChanged += OnSessionChanged;
        }
    }

    private void OnSessionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionViewModel.IsRenaming) && _session?.IsRenaming == true && this.IsAttachedToVisualTree())
        {
            TitleBox.Focus();
            TitleBox.SelectAll();
        }
    }

    private void OnTitleKeyDown(object? sender, KeyEventArgs e)
    {
        if (_session is not { } session)
        {
            return;
        }

        if (e.Key == Key.Return && session.RenameCommand.CanExecute(null))
        {
            e.Handled = true;
            session.RenameCommand.Execute(null);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            session.CancelRenameCommand.Execute(null);
        }
    }
}
