using Avalonia.Controls;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Чип ряда композера по типу view-model: текстовый (проект, модель) → <see cref="TextChipView"/>, с выбором
/// (харнес, аккаунт, права…) → <see cref="ChoiceChipView"/>. Выбор только между текстом и списком: тип значения
/// (string, PermissionMode) адаптеру не нужен, поэтому в XAML хватает не-дженерик классов.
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
            ChoiceChipViewModel => new ChoiceChipView(),
            _ => null,
        };
    }
}
