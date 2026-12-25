using Avalonia.Controls;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Чип ряда композера по типу view-model: текстовый (проект, модель) → <see cref="TextChipView"/>, с выбором (харнес, аккаунт,
/// права…) → <see cref="ChoiceChipView"/>. В XAML нельзя написать DataType для дженерика ChoiceChipViewModel&lt;T&gt;, поэтому выбор — здесь.
/// </summary>
public sealed class ComposerChipView : ContentControl
{
    public ComposerChipView()
    {
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center;
        DataContextChanged += (_, _) => Content = DataContext switch
        {
            TextChipViewModel => new TextChipView(),
            ChoiceChipViewModel<Protocol.PermissionMode> => new ChoiceChipView(),
            ChoiceChipViewModel<string> => new ChoiceChipView(),
            _ => null,
        };
    }
}
