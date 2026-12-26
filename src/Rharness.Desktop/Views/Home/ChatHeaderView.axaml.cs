using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Шапка чата: правка имени сессии (features 2.7, R0.3) — когда <see cref="SessionViewModel.IsRenaming"/> открывается, поле
/// получает фокус с выделенным текущим именем; Enter — <see cref="SessionViewModel.RenameCommand"/>, Esc — <see cref="SessionViewModel.CancelRenameCommand"/>.
/// Правка может открыться до того, как шапка создана (переименовать из сайдбара → сессия открывается уже с IsRenaming) и из
/// контекстного меню строки — попап закрывается после клика и возвращает фокус кнопке, поэтому фокус ставим отложенно.
/// </summary>
public partial class ChatHeaderView : UserControl
{
    private SessionViewModel? _session;

    public ChatHeaderView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_session?.IsRenaming == true)
        {
            FocusTitleBox();
        }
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
            if (session.IsRenaming)
            {
                FocusTitleBox(); // сессию открыли уже в режиме правки (из сайдбара)
            }
        }
    }

    private void OnSessionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionViewModel.IsRenaming) && _session?.IsRenaming == true)
        {
            FocusTitleBox();
        }
    }

    private void FocusTitleBox() => Dispatcher.UIThread.Post(() =>
    {
        if (_session?.IsRenaming == true && TitleBox.IsEffectivelyVisible)
        {
            TitleBox.Focus();
            TitleBox.SelectAll();
        }
    }, DispatcherPriority.Background);

    private async void OnTitleKeyDown(object? sender, KeyEventArgs e)
    {
        if (_session is not { } session)
        {
            return;
        }

        if (e.Key == Key.Return && session.RenameCommand.CanExecute)
        {
            e.Handled = true;
            await session.RenameCommand.ExecuteAsync();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            await session.CancelRenameCommand.ExecuteAsync();
        }
    }
}
