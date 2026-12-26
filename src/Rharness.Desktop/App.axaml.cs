using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Themes.Fluent;
using Rharness.Desktop.Updates;
using Rharness.Presentation;
using Rharness.Presentation.Updates;

namespace Rharness.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Composition root: <see cref="AppViewModel"/> поверх <see cref="SpawnSupervisorFactory"/> (супервизор — потомок,
    /// канал stdio), <see cref="UiDispatcher"/>, <see cref="VelopackUpdater"/> (обновления из GitHub Releases), метки
    /// проверки и настроек клиента в каталоге данных; окно 1440×900 «rharness», тёмная тема «Стекло»; подключение — при старте,
    /// автопроверка обновлений — через 10 с после окна и далее каждые 4 часа, в фоне (features 5.5). Headless-тесты создают
    /// окно сами с другим <c>ISupervisorFactory</c> — здесь только реальный запуск.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var app = new AppViewModel(new SpawnSupervisorFactory(), new UiDispatcher(), new VelopackUpdater(),
                new FileUpdateCheckStamp(RharnessData.UpdateCheckStampPath), new FileClientSettingsStore(RharnessData.ClientSettingsPath));
            app.Failed += error => Trace.TraceError("rharness: " + error);
            app.Update.Restarting += () => app.DisposeAsync().AsTask().GetAwaiter().GetResult(); // EOF на stdin = shutdown супервизора: сессии закрыты, код 0; дальше Velopack перезапускает

            var window = new MainWindow(app);
            window.Opened += async (_, _) =>
            {
                _ = UpdateChecksAsync(app.Update);
                await app.ConnectAsync(); // «ничего не настроено → го в настройки» или ошибка текстом
            };

            desktop.MainWindow = window;
            desktop.Exit += (_, _) => app.DisposeAsync().AsTask().GetAwaiter().GetResult(); // вышли — потомок-супервизор тоже (АДР-002)
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Фоновая проверка обновлений: через 10 с после окна (не мешать старту и подключению), далее каждые 4 часа; сам view-model
    /// решает по метке и настройкам (выключено — ничего). Ошибка тика — в лог, цикл живёт дальше; результат — карточка и тост.
    /// </summary>
    private static async Task UpdateChecksAsync(UpdateViewModel update)
    {
        await Task.Delay(TimeSpan.FromSeconds(10));
        while (true)
        {
            try
            {
                await update.CheckAutoAsync();
            }
            catch (Exception e)
            {
                Trace.TraceError("rharness: фоновая проверка обновлений: " + e);
            }

            await Task.Delay(UpdateViewModel.AutoCheckInterval);
        }
    }
}
