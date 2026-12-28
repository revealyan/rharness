using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Rharness.Desktop.Views.Home;
using Rharness.Desktop.Views.Home.Dock;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Меню команд сессии «⋯» в шапке чата (R0.6b): пункты по capabilities, /cost → session/command, ход идёт — slash тусклые,
/// SESSION_BUSY — заметка, compactBoundary — строка «Контекст сжат» в транскрипте.</summary>
public sealed class AgentCommandsViewTests : HeadlessTest
{
    private const string Commands =
        """{"commands":[{"id":"interrupt","title":"Прервать","kind":"method"},{"id":"compact","title":"Сжать контекст","kind":"slash","args":"instructions"},{"id":"context","title":"Контекст","kind":"slash"},{"id":"cost","title":"Стоимость","kind":"slash"},{"id":"model","title":"Модель","kind":"slash","args":"model"}]}""";

    private const string TurnEnd = """{"durationMs":10,"stopReason":"endTurn"}""";

    [Fact]
    public async Task Commands_menu_lists_slash_commands_runs_cost_and_shows_compact_boundary()
    {
        var busy = false;
        var supervisor = SessionScenario.Supervisor(fake =>
        {
            fake.On(Methods.SessionCommands, Commands);
            fake.On(Methods.SessionCommand, request => busy
                ? RpcMessage.Failure(request.Id!.Value, new RpcError((int)RpcErrorCode.SessionBusy, "busy"))
                : RpcMessage.Success(request.Id!.Value, JsonDocument.Parse("{}").RootElement.Clone()));
        });
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            await Ui.UntilAsync(() => session.AgentCommands.Menu.Count == 9); // R0.4b: + «Перенести в новую сессию»
            supervisor.Event("s_1", 2, "turnEnd", TurnEnd); // ход старта кончился
            await Ui.SettleAsync(app);
            window.UpdateLayout();

            var button = window.Find<Button>(candidate => candidate.Flyout is DockMenuFlyout { MenuSource: not null } && ToolTip.GetTip(candidate) as string == "Команды сессии")!;
            var menu = window.OpenFlyout(button);
            var popup = TopLevel.GetTopLevel(menu)!;
            popup.UpdateLayout();
            var items = menu.All<MenuItem>().ToList();
            Assert.Equal(["Прервать", "Переименовать", "Продолжить", "Перенести в новую сессию", "/compact", "/context", "/cost", "/model"], items.Select(item => TitleOf(item.Header)).ToArray());
            Assert.Single(menu.All<Separator>());
            Assert.NotNull(menu.All<TextBlock>(text => text.Text == "инструкции" && text.IsEffectivelyVisible).FirstOrDefault());
            Assert.Same(session.InterruptCommand, items[0].Command);
            // /cost — items[6]: в визуальном меню сепаратор — Separator, а не MenuItem (в Presentation.Menu он в списке, там /cost — [7])
            Assert.True(items[6].IsEffectivelyEnabled); // ход не идёт — /cost доступна
            window.Snapshot("r06-commands", popup);

            // ход идёт — slash-пункты тусклые; кончился — снова доступны (меню открыто)
            supervisor.Event("s_1", 3, "textDelta", """{"text":"Думаю"}""");
            await Ui.SettleAsync(app);
            popup.UpdateLayout();
            Assert.False(items[6].IsEffectivelyEnabled);
            supervisor.Event("s_1", 4, "turnEnd", TurnEnd);
            await Ui.SettleAsync(app);
            popup.UpdateLayout();
            Assert.True(items[6].IsEffectivelyEnabled);

            popup.Click(items[6]); // /cost
            await Ui.UntilAsync(() => supervisor.Count(Methods.SessionCommand) == 1);
            var call = supervisor.Request(Methods.SessionCommand).Params(ProtocolJson.Wire.SessionCommandParams);
            Assert.Equal(("s_1", "cost"), (call.SessionId, call.Command));

            // SESSION_BUSY (супервизор так ответил на команду при простое) — заметка в шапке, не ошибка композера
            busy = true;
            ((ICommand)session.AgentCommands.Menu[7].Command!).Execute(null); // /cost
            await Ui.UntilAsync(() => session.AgentCommands.Note is not null);
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("Предыдущий ход ещё идёт — команда не отправлена."));
            Assert.True(string.IsNullOrEmpty(session.Composer.Error));
            window.Snapshot("r06-commands-busy");

            // /compact → событие compactBoundary → строка в транскрипте
            supervisor.Event("s_1", 5, "compactBoundary", """{"trigger":"manual","preTokens":25421,"postTokens":1891,"durationMs":32700}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("Контекст сжат (/compact): 25k → 2k · 32 с"));
            window.Snapshot("r06-commands-compact");
        });
    }

    /// <summary>Заголовок пункта: строка или панель «название + подпись» (команды с аргументом).</summary>
    private static string TitleOf(object? header) => header switch
    {
        string text => text,
        StackPanel panel => panel.Children.OfType<TextBlock>().First().Text ?? string.Empty,
        _ => string.Empty,
    };
}
