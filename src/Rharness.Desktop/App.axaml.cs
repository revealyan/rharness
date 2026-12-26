using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Markup.Xaml;
using Avalonia.Themes.Fluent;
using Rharness.Desktop.Rendering;
using Rharness.Desktop.Updates;
using System.Linq;
using Rharness.Presentation;
using Rharness.Presentation.Updates;

namespace Rharness.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Composition root: <see cref="AppViewModel"/> поверх <see cref="StandaloneOrChildSupervisorFactory"/> (по настройке
    /// «Супервизор» в client-settings.json: отдельный процесс по паре пайпов — по умолчанию, R0.5b; или потомок по stdio),
    /// <see cref="UiDispatcher"/>, <see cref="VelopackUpdater"/> (обновления из GitHub Releases), метки проверки и настроек
    /// клиента в каталоге данных; окно 1440×900 «rharness», тёмная тема «Стекло»; подключение — при старте, автопроверка
    /// обновлений — через 10 с после окна и далее каждые 4 часа, в фоне (features 5.5). Headless-тесты создают окно сами
    /// с другим <c>ISupervisorFactory</c> — здесь только реальный запуск.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = new FileClientSettingsStore(RharnessData.ClientSettingsPath);
            var factory = new StandaloneOrChildSupervisorFactory(settings, dataRoot: RharnessData.Root, log: message => Trace.TraceError(message));
            var app = new AppViewModel(factory, new UiDispatcher(), new VelopackUpdater(),
                new FileUpdateCheckStamp(RharnessData.UpdateCheckStampPath), settings);
            app.Failed += error => Trace.TraceError("rharness: " + error);
            app.Update.Restarting += () => app.DisposeForRestartAsync().AsTask().GetAwaiter().GetResult(); // standalone: supervisor/shutdown — иначе старый супервизор останется с сессиями и заблокирует файл; child: EOF = shutdown; дальше Velopack перезапускает
            RenderHealthWatch.Fallback = () => RestartInSoftware(desktop, app); // «пустой рендер-цикл» → один перезапуск в software
            ShowFallbackNoteIfAsked(desktop);

            var window = new MainWindow(app);
            window.Opened += async (_, _) =>
            {
                _ = UpdateChecksAsync(app.Update);
                await app.ConnectAsync(); // «ничего не настроено → го в настройки» или ошибка текстом
            };

            desktop.MainWindow = window;
            desktop.Exit += (_, _) => app.DisposeAsync().AsTask().GetAwaiter().GetResult(); // вышли: потомок-супервизор уходит вместе с нами (АДР-002); отдельный — остаётся, сессии живут (R0.5b)
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Страховка без GPU (docs/references-2/no-gpu.md): рендер-цикл падает — запускаем себя с <c>--rendering=software</c>
    /// и выходим (супервизор-потомок — EOF, сессии закрываются; отдельный — остаётся, новая оболочка подключится к нему).
    /// Метка в каталоге данных не даёт циклу повториться: следующий старт сам выберет software.
    /// </summary>
    private static void RestartInSoftware(IClassicDesktopStyleApplicationLifetime desktop, AppViewModel app)
    {
        Trace.TraceError("rharness: рендер-цикл падает — перезапуск в программном режиме");
        var exe = Environment.ProcessPath;
        if (exe is not null)
        {
            Process.Start(new ProcessStartInfo(exe, RenderModeSelector.Option + "software " + RenderModeSelector.AfterFallback) { UseShellExecute = false });
        }

        app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        desktop.Shutdown();
    }

    /// <summary>После страховки — одно пояснение, что работаем в программном режиме (пока пользователь не закроет).</summary>
    private void ShowFallbackNoteIfAsked(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (!Environment.GetCommandLineArgs().Any(arg => arg.Equals(RenderModeSelector.AfterFallback, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var ok = new Button { Content = "Понятно", HorizontalAlignment = HorizontalAlignment.Right };
        var note = new Window
        {
            Title = "rharness",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 14,
                        Text = "Не получилось запустить GPU-отрисовку — работаю в программном режиме (окно нарисовано без ускорения). Если GPU появится — например, обновится драйвер — запустите с --rendering=auto.",
                    },
                    ok,
                },
            },
        };
        ok.Click += (_, _) => note.Close();
        if (desktop.MainWindow is { } owner)
        {
            note.Show(owner);
        }
        else
        {
            note.Show();
        }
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
