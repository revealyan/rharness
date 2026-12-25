using Avalonia.Controls;
using Avalonia.Interactivity;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

public partial class ProcessCardView : UserControl
{
    public ProcessCardView() => InitializeComponent();

    /// <summary>«✕» в шапке (v2): карточка скрывается (IsVisible view-model; вернуть — меню «Карточка»).</summary>
    private void OnClose(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CardViewModelBase card)
        {
            card.IsVisible = false;
        }
    }
}
