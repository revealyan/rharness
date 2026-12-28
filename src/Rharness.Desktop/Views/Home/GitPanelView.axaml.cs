using Avalonia.Controls;

namespace Rharness.Desktop.Views.Home;

/// <summary>Панель «Git»: статус, Changes/Staged, дифф, история, ветки — всё биндингами к <c>GitViewModel</c>, кода-бихайвенда нет.</summary>
public partial class GitPanelView : UserControl
{
    public GitPanelView() => InitializeComponent();
}
