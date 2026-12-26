using Avalonia;
using Avalonia.Controls;
using Rharness.Desktop.Layout;
using Rharness.Desktop.Updates;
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
        FitToWorkArea();
#if DEBUG
        this.AttachDevTools();
#endif
    }

    /// <summary>Окно с корнем приложения: MainView наследует DataContext и биндится к AppViewModel. Здесь же — сервисы
    /// Desktop для сайдбара (R0.3): системный диалог папки для «+ Проект» и файл раскладки в каталоге данных (свёртка
    /// переживает перезапуск); composition root приложения правит другая задача, поэтому точка проводки — окно.</summary>
    public MainWindow(AppViewModel app) : this()
    {
        app.UseDesktopServices(new StorageProviderFolderPicker(), new FileShellLayoutStore(RharnessData.ShellLayoutPath));
        DataContext = app;
    }

    /// <summary>
    /// Размер 1440×900 задан в DIP (Avalonia), на 150 % это 2160×1350 px — на большом экране помещается, и баннер первого
    /// запуска цел (проверено 2026-12-25, 2880×1800 @ 150 %). Но на экране 1920×1200 при 150 % (1280×800 DIP) такое окно
    /// вылезло бы за край — обрезалось бы справа и снизу. Поэтому стартовый размер ужимаем до рабочей области экрана,
    /// не ниже MinWidth/MinHeight; CanResize остаётся true — человек тянет сам.
    /// </summary>
    private void FitToWorkArea()
    {
        var screen = Screens.Primary;
        if (screen is null)
        {
            return;
        }

        var work = screen.WorkingArea.Size.ToSize(screen.Scaling);
        Width = Math.Min(Width, Math.Max(MinWidth, work.Width - 16));
        Height = Math.Min(Height, Math.Max(MinHeight, work.Height - 16));
    }
}
