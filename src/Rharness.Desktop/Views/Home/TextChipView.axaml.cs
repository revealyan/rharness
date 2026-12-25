using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

namespace Rharness.Desktop.Views.Home;

/// <summary>Чип-текст: клик открывает поповер с полем (путь к папке проекта / модель), привязанным к <c>Value</c> view-model.</summary>
public partial class TextChipView : UserControl
{
    public TextChipView()
    {
        InitializeComponent();
        Chip.PointerPressed += OnChipPressed;
    }

    private void OnChipPressed(object? sender, PointerPressedEventArgs e) => FlyoutBase.ShowAttachedFlyout(Chip);
}
