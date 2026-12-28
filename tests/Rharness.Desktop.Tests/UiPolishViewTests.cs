using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>
/// R0.12a — полировка шапки чата и сайдбара: длинное имя обрезается и не заезжает на меню режима (TitleMaxWidth), шапка чата и первая
/// плитка сайдбара — не под полосой рамки окна (отступ ≥ 40 от края), низ сайдбара — один ряд кнопок одной высоты.
/// </summary>
public sealed class UiPolishViewTests : HeadlessTest
{
    private const string LongTitle = "Перенести сайдбар на Perimeter v2 и проверить отступы, шрифты, обрезку и состояния hover во всех колонках сразу";

    [Fact]
    public async Task Long_title_is_trimmed_and_does_not_overlap_mode_menu()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            window.UpdateLayout();
            var header = window.Find<ChatHeaderView>()!;
            var title = header.Find<TextBlock>(block => block.Name == "TitleText")!;
            var mode = header.Find<ChoiceChip>(chip => chip.DataContext == session.Mode)!;
            var chip = header.Find<Chip>(chip => chip.Name == "ProjectChip")!;
            var status = header.Find<StackPanel>(panel => panel.Name == "StatusPanel")!;
            Assert.False(title.TextLayout.TextLines[0].HasCollapsed); // короткое имя — целиком
            await session.RenameAsync(LongTitle); // как после Enter в поле правки имени
            await Ui.UntilAsync(() => session.Title == LongTitle); // имя ставится через dispatcher
            window.UpdateLayout();
            Assert.Equal(LongTitle, title.Text); // текст в дереве полный — полное имя в подсказке
            Assert.True(title.TextLayout.TextLines[0].HasCollapsed, "имя обрезано многоточием");
            var titleRight = title.TranslatePoint(new Point(title.Bounds.Width, 0), window)!.Value.X;
            var chipLeft = chip.TranslatePoint(new Point(0, 0), window)!.Value.X;
            Assert.Equal(8, chipLeft - titleRight, 1); // имя → чип 8
            var modeLeft = mode.TranslatePoint(new Point(0, 0), window)!.Value.X;
            Assert.True(status.TranslatePoint(new Point(status.Bounds.Width, 0), window)!.Value.X + 16 <= modeLeft + 0.5, "статус не доезжает до меню режима (зазор 16)");
            window.Snapshot("r12a-header");

            // узкое окно (MinWidth 960 → чат 316 px): имя сжимается первым, чип и статус остаются на месте
            window.Width = 960;
            await Ui.Flush();
            window.UpdateLayout();
            Assert.Equal(960, window.Bounds.Width);
            Assert.True(title.Bounds.Width < 80, $"имя ужалось до {title.Bounds.Width}");
            Assert.True(title.TranslatePoint(new Point(title.Bounds.Width, 0), window)!.Value.X <= chip.TranslatePoint(new Point(0, 0), window)!.Value.X + 0.5); // имя не наезжает на чип и при нуле
            window.Snapshot("r12a-header-narrow");
            window.Width = 1440;
            await Ui.Flush();
        });
    }

    [Fact]
    public async Task Header_and_sidebar_start_below_title_bar()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            await SessionScenario.StartedAsync(app, window);
            window.UpdateLayout();
            var title = window.Find<ChatHeaderView>()!.Find<TextBlock>(block => block.Name == "TitleText")!;
            var top = title.TranslatePoint(new Point(0, 0), window)!.Value.Y;
            Assert.True(top >= 40, $"заголовок чата на y={top}, должен быть ≥ 40 (полоса рамки 32)");
            var tab = window.Find<Border>(border => border.Name == "MachineTab")!;
            Assert.True(tab.TranslatePoint(new Point(0, 0), window)!.Value.Y >= 40); // сайдбар — тот же отступ
        });
    }

    [Fact]
    public async Task Sidebar_bottom_row_has_uniform_buttons()
    {
        var supervisor = SessionScenario.Supervisor(fake => fake.On(Methods.SessionList,
            """{"sessions":[{"sessionId":"s_old","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":null,"state":"exited","waitingForApproval":false,"createdAt":"2026-12-25T10:30:00.000Z","title":"Старое","endReason":"closed","archived":true}]}"""));
        await using var _ = supervisor;
        await WindowAsync(supervisor, (app, window) =>
        {
            window.UpdateLayout();
            var sidebar = window.Find<SidebarView>()!;
            var buttons = new[]
            {
                sidebar.Find<Button>(button => button.Name == "SettingsButton")!,
                sidebar.Find<Button>(button => button.IsEffectivelyVisible && button.Command == app.Shell!.ToggleArchiveCommand)!, // «Архив (1)» — виден, архив не пуст (кнопка рейки скрыта)
                sidebar.Find<Button>(button => button.Name == "ImportButton")!,
            };
            Assert.All(buttons, button => Assert.Equal(32, button.Bounds.Height)); // одна высота
            var tops = buttons.Select(button => button.TranslatePoint(new Point(0, 0), window)!.Value.Y).Order().ToArray();
            Assert.Equal(8, tops[1] - tops[0] - 32, 1); // между «Импорт» и «Архив» 8
            Assert.Equal(8, tops[2] - tops[1] - 32, 1); // между «Архив» и «Настройки» 8
            Assert.Equal(12, window.Bounds.Height - tops[2] - 32, 1); // снизу 12
            Assert.All(buttons, button => Assert.Equal(12, button.TranslatePoint(new Point(0, 0), window)!.Value.X, 1)); // поля 12
            window.Snapshot("r12a-sidebar-bottom");
            return Task.CompletedTask;
        });
    }
}
