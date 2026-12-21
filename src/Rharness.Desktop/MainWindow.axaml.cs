using Avalonia.Controls;
#if DEBUG
// DevTools (пакет Avalonia.Diagnostics): расширение AttachDevTools в 11.x живёт в пространстве имён Avalonia
using Avalonia;
#endif

namespace Rharness.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
#if DEBUG
        this.AttachDevTools();
#endif
    }
}
