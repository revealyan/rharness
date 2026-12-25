using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Баг-лист 5: не-дженерик поверхность чипов выбора — view работает без switch по типу дженерика.</summary>
public class ChipViewModelTests
{
    [Fact]
    public void ЧипПрав_ЧерезБазовыйТип_ВариантыСтроками_ВыборЗначением_Событие()
    {
        var typed = new ChoiceChipViewModel<PermissionMode>("Права");
        typed.SetOptions(ComposerViewModel.Modes, PermissionMode.Default);
        ChoiceChipViewModel chip = typed; // так видит view

        Assert.Equal(["Default", "AcceptEdits", "Plan", "BypassPermissions"], chip.Options.Select(option => option.Value).ToArray());
        Assert.Equal(["по умолчанию", "правки разрешены", "план", "без вопросов"], chip.Options.Select(option => option.Title).ToArray());
        Assert.Equal("Default", chip.SelectedValue);
        Assert.Equal("по умолчанию", chip.ValueText);

        var changes = 0;
        chip.SelectionChanged += changed => changes++;
        chip.SelectedValue = "Plan"; // человек выбрал пункт в контроле — значением
        Assert.Equal((PermissionMode.Plan, "план", "Права: план", 1), (typed.Selected!.Value, chip.ValueText, chip.DisplayText, changes));
        Assert.Same(chip, typed);

        chip.SelectedValue = "Plan"; // то же значение — без события
        Assert.Equal(1, changes);
        chip.SelectedValue = "нет-такого"; // незнакомое значение ничего не меняет
        Assert.Equal((PermissionMode.Plan, 1), (typed.Selected!.Value, changes));

        typed.Selected = ComposerViewModel.Modes.First(mode => mode.Value == PermissionMode.BypassPermissions); // из view-model
        Assert.Equal(("BypassPermissions", 2), (chip.SelectedValue, changes));
    }

    [Fact]
    public void ЧипСтроковый_ЗначениеСовпадаетСТипизированным()
    {
        var typed = new ChoiceChipViewModel<string>("Харнес");
        typed.SetOptions([new ChipOption<string>("claude", "Claude Code"), new ChipOption<string>("codex", "Codex")], "codex");
        ChoiceChipViewModel chip = typed;

        Assert.Equal("codex", chip.SelectedValue);
        chip.SelectedValue = "claude";
        Assert.Equal("claude", typed.SelectedValue); // спека берёт типизированное значение
        chip.SelectedValue = null;
        Assert.Null(typed.Selected);
        Assert.Equal(string.Empty, chip.ValueText);
    }
}
