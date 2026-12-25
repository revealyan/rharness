using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Rharness.Desktop.Controls;

namespace Rharness.Desktop.Tests;

/// <summary>Контролы «Стекла» — контракт для главного окна: свойства, состояния, шаблоны.</summary>
public sealed class ControlsTests : HeadlessTest
{
    [Fact]
    public async Task Chip_shows_label_and_text_hides_empty_label()
    {
        await ControlAsync<Chip>((chip, window) =>
        {
            Assert.Equal("Харнес", chip.Find<TextBlock>(text => text.Classes.Contains("caption"))?.Text);
            Assert.Equal("Claude Code", chip.Find<TextBlock>(text => text.Text == "Claude Code")?.Text);
            chip.Label = null;
            window.UpdateLayout();
            Assert.False(chip.Find<TextBlock>(text => text.Classes.Contains("caption"))!.IsEffectivelyVisible);
        }, chip => { chip.Label = "Харнес"; chip.DisplayText = "Claude Code"; });
    }

    [Fact]
    public async Task Chip_selected_accent_border_disabled_dimmed_opacity()
    {
        await ControlAsync<Chip>((chip, _) =>
        {
            var border = chip.Find<Border>()!;
            Assert.Equal(Avalonia.Media.Colors.Transparent, BrushColor(border.BorderBrush));
            chip.IsSelected = true;
            Assert.Equal(Avalonia.Media.Color.Parse("#7c8cff"), BrushColor(border.BorderBrush));
            chip.IsEnabled = false;
            Assert.Equal(0.75, chip.Opacity); // притушен, но читается (запущенная сессия показывает спеку)
        });
    }

    [Fact]
    public async Task ChoiceChip_click_opens_flyout_and_selection_updates_text()
    {
        await ControlAsync<ChoiceChip>((chip, window) =>
        {
            window.Click(chip);
            Assert.True(chip.IsDropDownOpen);
            chip.SelectedValue = "opus";
            Assert.Equal("Opus 4.6", chip.DisplayText);
        }, chip =>
        {
            chip.Label = "Модель";
            chip.Options = [new ChipOption("sonnet", "Sonnet 4.6"), new ChipOption("opus", "Opus 4.6")];
        });
    }

    [Fact]
    public async Task StatusDot_color_follows_state()
    {
        await ControlAsync<StatusDot>((dot, _) =>
        {
            var ellipse = dot.Find<Ellipse>()!;
            Assert.Equal(Avalonia.Media.Color.Parse("#88888d"), BrushColor(ellipse.Fill));
            dot.State = StatusDotState.Ok;
            Assert.Equal(Avalonia.Media.Color.Parse("#30d158"), BrushColor(ellipse.Fill));
            dot.State = StatusDotState.Error;
            Assert.Equal(Avalonia.Media.Color.Parse("#ff453a"), BrushColor(ellipse.Fill));
            dot.State = StatusDotState.Warning;
            Assert.Equal(Avalonia.Media.Color.Parse("#ff9f0a"), BrushColor(ellipse.Fill));
        });
    }

    [Fact]
    public async Task ProgressLine_binds_percent_indeterminate_and_text()
    {
        await ControlAsync<ProgressLine>((line, window) =>
        {
            var bar = line.Find<ProgressBar>()!;
            Assert.Equal(0, bar.Value);
            line.Percent = 45;
            Assert.Equal(45, bar.Value);
            Assert.False(bar.IsIndeterminate);
            line.Text = "загрузка · 45%";
            window.UpdateLayout();
            Assert.True(line.Find<TextBlock>(text => text.Text == "загрузка · 45%")!.IsEffectivelyVisible);
            line.Percent = null;
            line.IsIndeterminate = true;
            Assert.True(bar.IsIndeterminate);
            Assert.Equal(0, bar.Value);
        });
    }

    [Fact]
    public async Task EmptyState_shows_title_message_and_runs_action()
    {
        var command = new CountingCommand();
        await ControlAsync<EmptyState>((state, window) =>
        {
            Assert.NotNull(state.Find<TextBlock>(text => text.Text == "Заголовок"));
            Assert.NotNull(state.Find<TextBlock>(text => text.Text == "Пояснение"));
            var button = state.Find<Button>()!;
            Assert.Equal("Действие", button.Content);
            window.Click(button);
            Assert.Equal(1, command.Executes);
            state.ActionText = null;
            window.UpdateLayout();
            Assert.False(button.IsEffectivelyVisible);
        }, state =>
        {
            state.Title = "Заголовок";
            state.Message = "Пояснение";
            state.ActionText = "Действие";
            state.ActionCommand = command;
        });
    }

    /// <summary>Окно с одним контролом по центру; настройка — до показа, проверки — после раскладки.</summary>
    private Task ControlAsync<T>(Action<T, Window> body, Action<T>? configure = null) where T : Control, new() => OnUiAsync<bool>(() =>
    {
        var control = new T();
        configure?.Invoke(control);
        var window = new Window { Width = 600, Height = 400, Content = control };
        window.Show();
        try
        {
            window.UpdateLayout();
            body(control, window);
        }
        finally
        {
            window.Close();
        }

        return Task.FromResult(true);
    });

    private static Avalonia.Media.Color BrushColor(IBrush? brush) => brush is ISolidColorBrush solid ? solid.Color : Avalonia.Media.Colors.Transparent;

    private sealed class CountingCommand : ICommand
    {
        public int Executes { get; private set; }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => Executes++;

        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
