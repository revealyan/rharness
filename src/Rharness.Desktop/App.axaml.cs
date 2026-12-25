using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Themes.Fluent;
using Rharness.Presentation;

namespace Rharness.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Composition root: <see cref="AppViewModel"/> поверх <see cref="SpawnSupervisorFactory"/> (супервизор — потомок,
    /// канал stdio) и <see cref="UiDispatcher"/>; окно 1440×900 «rharness», тёмная тема «Стекло»; подключение — при старте.
    /// Headless-тесты создают окно сами с другим <c>ISupervisorFactory</c> — здесь только реальный запуск.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var app = new AppViewModel(new SpawnSupervisorFactory(), new UiDispatcher());
            app.Failed += error => Trace.TraceError("rharness: " + error);

            var window = new MainWindow(app);
            window.Opened += async (_, _) => await app.ConnectAsync(); // «ничего не настроено → го в настройки» или ошибка текстом

            desktop.MainWindow = window;
            desktop.Exit += (_, _) => app.DisposeAsync().AsTask().GetAwaiter().GetResult(); // вышли — потомок-супервизор тоже (АДР-002)
        }

        base.OnFrameworkInitializationCompleted();
    }
}
