using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views.Home;
using Rharness.Desktop.Views;
using Rharness.Presentation;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Экран соединения (кадр H, состояния): «Подключение…» с бегущей полосой, ошибка — карточка с «Повторить».</summary>
public sealed partial class MainWindowTests
{
    [Fact]
    public async Task Connecting_screen_shows_indeterminate_progress_until_handshake()
    {
        RpcMessage? held = null;
        var supervisor = new FakeSupervisor(fake => fake.On(Methods.Initialize, request =>
        {
            held = request; // супервизор «думает» — handshake не отвечаем, пока тест не снимет кадр
            return null;
        }));
        await using var _ = supervisor;
        await OnUiAsync(async () =>
        {
            var app = new AppViewModel(new FakeSupervisorFactory(supervisor), new UiDispatcher());
            var window = new MainWindow(app);
            window.Show();
            try
            {
                var connecting = app.ConnectAsync();
                await Ui.Flush();
                Assert.Equal(ConnectionState.Connecting, app.ConnectionState);
                window.UpdateLayout();
                Assert.False(window.Find<FirstRunView>()!.IsEffectivelyVisible);
                Assert.False(window.Find<SidebarView>()!.IsEffectivelyVisible); // главная без супервизора не показывается
                Assert.NotNull(window.VisibleText("Подключение к супервизору…"));
                var line = window.Find<ProgressLine>(progress => progress.IsIndeterminate && progress.IsEffectivelyVisible);
                Assert.NotNull(line); // индикатор — бегущая полоса
                window.Snapshot("connecting");

                supervisor.Reply(held!, FakeSupervisor.Handshake);
                await connecting;
                await Ui.SettleAsync(app);
                Assert.Equal(ConnectionState.Connected, app.ConnectionState);
                Assert.Empty(window.All<ProgressLine>(progress => progress.IsEffectivelyVisible));
            }
            finally
            {
                window.Close();
            }

            return true;
        });
    }

    [Fact]
    public async Task Connection_error_is_a_card_with_retry()
    {
        var supervisor = new FakeSupervisor(fake => fake.On(Methods.Initialize, request => RpcMessage.Failure(request.Id, new RpcError(-32000, "supervisor broken"))));
        await using var _ = supervisor;
        await OnUiAsync(async () =>
        {
            var app = new AppViewModel(new FakeSupervisorFactory(supervisor), new UiDispatcher());
            var window = new MainWindow(app);
            window.Show();
            try
            {
                await app.ConnectAsync();
                await Ui.Flush();
                window.UpdateLayout();
                Assert.NotNull(window.VisibleText("Не получилось подключиться"));
                Assert.NotNull(window.VisibleText(app.ConnectionError!));
                Assert.True(window.Button(app.ReconnectCommand).IsEffectivelyVisible);
                Assert.Empty(window.All<TextBlock>(text => text.Text == "Подключение к супервизору…" && text.IsEffectivelyVisible));
                Assert.Empty(window.All<ProgressLine>(progress => progress.IsEffectivelyVisible)); // полосы больше нет
                var card = window.Find<Border>(border => border.Classes.Contains("card") && border.IsEffectivelyVisible);
                Assert.NotNull(card); // ошибка — карточкой
                window.Snapshot("connection-failed");
            }
            finally
            {
                window.Close();
            }

            return true;
        });
    }
}
