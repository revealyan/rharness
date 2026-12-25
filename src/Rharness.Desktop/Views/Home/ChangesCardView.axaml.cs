using Avalonia.Controls;
using Avalonia.Interactivity;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

public partial class ChangesCardView : UserControl
{
    public ChangesCardView() => InitializeComponent();

    /// <summary>Клик по строке файла — открыть его дифф. У карточки нет команды (Open — метод), поэтому код-бихайнд.</summary>
    private void OnFileClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: FileChangeViewModel file } && DataContext is ChangesCardViewModel card)
        {
            card.Open(file);
        }
    }
}
