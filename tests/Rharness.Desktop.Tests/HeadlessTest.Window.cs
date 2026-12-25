using Avalonia.Controls;
using Rharness.Presentation;

namespace Rharness.Desktop.Tests;

public abstract partial class HeadlessTest
{
    /// <summary>
    /// Показанное окно с подключённым к фиктивному супервизору приложением (после пересчёта «готово»); в конце — закрывается.
    /// </summary>
    protected Task WindowAsync(FakeSupervisor supervisor, Func<AppViewModel, MainWindow, Task> body) => OnUiAsync(async () =>
    {
        var (app, window) = await ConnectAsync(supervisor);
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
    protected Task SettingsAsync(FakeSupervisor supervisor, Func<AppViewModel, MainWindow, Task> body) =>
        WindowAsync(supervisor, async (app, window) =>
        {
            await app.OpenSettings();
            await body(app, window);
        });

    private static async Task<(AppViewModel App, MainWindow Window)> ConnectAsync(FakeSupervisor supervisor)
    {
        var app = new AppViewModel(new FakeSupervisorFactory(supervisor), new UiDispatcher());
        var window = new MainWindow(app);
        window.Show();
        await app.ConnectAsync();
        await Ui.SettleAsync(app);
        Assert.Equal(ConnectionState.Connected, app.ConnectionState);
        return (app, window);
    }
}
