using Avalonia;
using Avalonia.Controls;
using Rharness.Presentation;
#if DEBUG
// DevTools (пакет Avalonia.Diagnostics): расширение AttachDevTools в 11.x живёт в пространстве имён Avalonia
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

    /// <summary>Окно с корнем приложения: MainView наследует DataContext и биндится к AppViewModel.</summary>
    public MainWindow(AppViewModel app) : this()
    {
        DataContext = app;
    }
}
