using Avalonia.Controls;
using Rharness.Presentation;
using Rharness.Presentation.Shell;
using Rharness.Presentation.Updates;

namespace Rharness.Desktop.Tests;

public abstract partial class HeadlessTest
{
    /// <summary>
    /// Показанное окно с подключённым к фиктивному супервизору приложением (после пересчёта «готово»); в конце — закрывается.
    /// <paramref name="updater"/> — фиктивный обновлятор для карточки и вкладки «О программе» (иначе — «не установлено»);
    /// <paramref name="settings"/> — настройки клиента (в памяти), например флаг «обновлено до» для тоста после рестарта;
    /// <paramref name="layoutStore"/> — раскладка оболочки (свёртка сайдбара, R0.3), по умолчанию в памяти;
    /// <paramref name="folderPicker"/> — диалог выбора папки для «+ Проект» (R0.3), по умолчанию ничего не выбирает.
    /// </summary>
    protected Task WindowAsync(FakeSupervisor supervisor, Func<AppViewModel, MainWindow, Task> body, IUpdater? updater = null, IClientSettingsStore? settings = null,
        IShellLayoutStore? layoutStore = null, IFolderPicker? folderPicker = null) => OnUiAsync(async () =>
    {
        var (app, window) = await ConnectAsync(supervisor, updater, settings, layoutStore, folderPicker);
        try
        {
            await body(app, window);
        }
        finally
        {
            window.Close();
        }

        return true;
    });

    /// <summary>То же, сразу на странице настроек (как по кнопке баннера).</summary>
    protected Task SettingsAsync(FakeSupervisor supervisor, Func<AppViewModel, MainWindow, Task> body, IUpdater? updater = null, IClientSettingsStore? settings = null) =>
        WindowAsync(supervisor, async (app, window) =>
        {
            await app.OpenSettings();
            await body(app, window);
        }, updater, settings);

    private static async Task<(AppViewModel App, MainWindow Window)> ConnectAsync(FakeSupervisor supervisor, IUpdater? updater, IClientSettingsStore? settings,
        IShellLayoutStore? layoutStore, IFolderPicker? folderPicker)
    {
        var app = new AppViewModel(new FakeSupervisorFactory(supervisor), new UiDispatcher(), updater, settings: settings, folderPicker: folderPicker, layoutStore: layoutStore ?? new MemoryShellLayoutStore());
        var window = new MainWindow(app);
        window.Show();
        await app.ConnectAsync();
        await Ui.SettleAsync(app);
        Assert.Equal(ConnectionState.Connected, app.ConnectionState);
        return (app, window);
    }
}
