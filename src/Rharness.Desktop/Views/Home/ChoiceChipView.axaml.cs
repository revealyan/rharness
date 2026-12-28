using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Адаптер <see cref="ChoiceChipViewModel"/> → <c>Controls.ChoiceChip</c>: варианты — строками из view-model, выбор
/// человека в списке меняет <c>SelectedValue</c> view-model (типизированное значение подберёт наследник), изменение
/// в view-model (SetOptions, ApplyStart) — обратно в контрол. Тип дженерика адаптеру не нужен — switch по типу ушёл.
/// </summary>
public partial class ChoiceChipView : UserControl
{
    private ChoiceChipViewModel? _model;
    private bool _syncing; // заливаем контрол из view-model — обратную запись не делать

    public ChoiceChipView()
    {
        InitializeComponent();
        Chip.PropertyChanged += OnChipChanged;
        Chip.OptionActivated += (_, option) => _model?.ActivateOption(ToModel(option)); // серый «не установлен → Установить» (R0.11b)
        DataContextChanged += (_, _) => Bind();
    }

    private static Rharness.Presentation.Session.ChipOption ToModel(Controls.ChipOption option) =>
        new(option.Value, option.Label, option.IsEnabled, option.Note);

    private void Bind()
    {
        if (_model is { } previous)
        {
            previous.SelectionChanged -= OnModelSelectionChanged;
            previous.PropertyChanged -= OnModelChanged;
        }

        _model = null;
        _syncing = true; // сброс SelectedValue тоже поднимает PropertyChanged — не стереть выбор view-model
        try
        {
            Chip.Options = [];
            Chip.SelectedValue = null;
            if (DataContext is not ChoiceChipViewModel chip)
            {
                return;
            }

            _model = chip;
            chip.SelectionChanged += OnModelSelectionChanged;
            chip.PropertyChanged += OnModelChanged;
            Sync();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnModelSelectionChanged(ChoiceChipViewModel _) => Sync();

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChoiceChipViewModel.Options))
        {
            Sync();
        }
    }

    /// <summary>Контрол из view-model: варианты и выбранное значение.</summary>
    private void Sync()
    {
        if (_model is not { } chip)
        {
            return;
        }

        _syncing = true;
        try
        {
            Chip.Options = chip.Options.Select(option => new Controls.ChipOption(option.Value, option.Title, option.IsEnabled, option.Note)).ToArray();
            Chip.SelectedValue = chip.SelectedValue;
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>Контрол сменил значение (пункт меню) — в view-model тем же значением.</summary>
    private void OnChipChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (!_syncing && change.Property == Controls.ChoiceChip.SelectedValueProperty && _model is { } chip)
        {
            chip.SelectedValue = change.GetNewValue<string?>();
        }
    }
}
