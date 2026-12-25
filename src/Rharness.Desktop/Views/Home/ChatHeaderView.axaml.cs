using Avalonia.Controls;
using Rharness.Desktop.Controls;

namespace Rharness.Desktop.Views.Home;

public partial class ChatHeaderView : UserControl
{
    public ChatHeaderView()
    {
        InitializeComponent();
        // Режим транскрипта: пока один пункт (Normal) — Thinking / Verbose позже (feature 10.3)
        Mode.Options = [new ChipOption("normal", "Normal")];
        Mode.SelectedValue = "normal";
    }
}
