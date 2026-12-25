using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Themes.Fluent;
using Rharness.Desktop.Updates;
using Rharness.Presentation;

namespace Rharness.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Composition root: <see cref="AppViewModel"/> поверх <see cref="SpawnSupervisorFactory"/> (супервизор — потомок,
    /// канал stdio), <see cref="UiDispatcher"/>, <see cref="VelopackUpdater"/> (обновления из GitHub Releases) и метки
    /// ежедневной проверки в каталоге данных; окно 1440×900 «rharness», тёмная тема «Стекло»; подключение — при старте,
    /// автопроверка обновлений — там же, в фоне. Headless-тесты создают окно сами с другим <c>ISupervisorFactory</c> —
    /// здесь только реальный запуск.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var app = new AppViewModel(new SpawnSupervisorFactory(), new UiDispatcher(), new VelopackUpdater(), new FileUpdateCheckStamp(RharnessData.UpdateCheckStampPath));
            app.Failed += error => Trace.TraceError("rharness: " + error);
            app.Update.Restarting += () => app.DisposeAsync().AsTask().GetAwaiter().GetResult(); // супервизор и сессии — вниз, дальше Velopack перезапускает

            var window = new MainWindow(app);
            window.Opened += async (_, _) =>
            {
                _ = app.Update.CheckAutoAsync(); // не чаще раза в день, ошибки — только на вкладке «О программе»
                await app.ConnectAsync(); // «ничего не настроено → го в настройки» или ошибка текстом
            };

            desktop.MainWindow = window;
            desktop.Exit += (_, _) => app.DisposeAsync().AsTask().GetAwaiter().GetResult(); // вышли — потомок-супервизор тоже (АДР-002)
        }

        base.OnFrameworkInitializationCompleted();
    }
}
