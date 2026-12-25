using System.ComponentModel;
using Avalonia.Controls;
using Rharness.Desktop.Controls;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Адаптер <see cref="ChoiceChipViewModel{T}"/> → <see cref="ChoiceChip"/>: у view-model дженерик, у контрола — строки.
/// Варианты → <c>ChipOption</c> (значение строкой), выбор из списка → <c>Selected</c> view-model, изменение в view-model
/// (ApplyStart) → обратно в контрол. Пока два типа: харнес/аккаунт/ветка/усилие — string, права — PermissionMode.
/// </summary>
public partial class ChoiceChipView : UserControl
{
    private INotifyPropertyChanged? _model;

    public ChoiceChipView()
    {
        InitializeComponent();
        Chip.Selected += OnSelected;
        DataContextChanged += (_, _) => Bind();
    }

    private void Bind()
    {
        if (_model is { } previous)
        {
            previous.PropertyChanged -= OnModelChanged;
        }

        Chip.Options = [];
        Chip.SelectedValue = null;
        switch (DataContext)
        {
            case ChoiceChipViewModel<string> chip:
                Chip.Options = chip.Options.Select(option => new ChipOption(option.Value, option.Title)).ToArray();
                break;
            case ChoiceChipViewModel<PermissionMode> chip:
                Chip.Options = chip.Options.Select(option => new ChipOption(option.Value.ToString() ?? string.Empty, option.Title)).ToArray();
                break;
            default:
                return;
        }

        Sync();
        _model = (ChipViewModel)DataContext;
        _model.PropertyChanged += OnModelChanged;
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChoiceChipViewModel<object>.Selected))
        {
            Sync();
        }
    }

    private void Sync() => Chip.SelectedValue = DataContext switch
    {
        ChoiceChipViewModel<string> chip => chip.Selected?.Value,
        ChoiceChipViewModel<PermissionMode> chip => chip.Selected?.Value.ToString(),
        _ => null,
    };

    private void OnSelected(object? sender, ChipOption option)
    {
        switch (DataContext)
        {
            case ChoiceChipViewModel<string> chip:
                chip.Selected = chip.Options.FirstOrDefault(candidate => candidate.Value == option.Value);
                break;
            case ChoiceChipViewModel<PermissionMode> chip:
                chip.Selected = chip.Options.FirstOrDefault(candidate => candidate.Value.ToString() == option.Value);
                break;
        }
    }
}
