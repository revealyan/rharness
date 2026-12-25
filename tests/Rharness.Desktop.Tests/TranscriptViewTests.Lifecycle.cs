using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Транскрипт: карточка апрува (feature 5.3), итог хода / ошибка / «процесс умер» (5.5, 5.6), автопрокрутка.</summary>
public sealed partial class TranscriptViewTests : HeadlessTest
{
    [Fact]
    public async Task Approval_card_shows_buttons_allow_sends_respond_and_resolve_closes_it()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            supervisor.Event("s_1", 2, "approval",
                """{"approvalId":"a_01","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","status":"pending"}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();
            var approval = Assert.Single(session.Transcript.OfType<ApprovalItem>());
            var card = window.Find<ApprovalView>()!;
            Assert.True(card.IsEffectivelyVisible);
            Assert.NotNull(card.VisibleText("Разрешить команду?")); // знак предупреждения — иконка перед заголовком
            Assert.NotNull(card.VisibleText("Bash"));
            Assert.NotNull(card.VisibleText("Запустить команду: dotnet test"));
            Assert.NotNull(card.VisibleText("{\"command\":\"dotnet test\"}")); // аргументы — код-блоком
            var allow = card.Find<Button>(button => button.Content as string == "Разрешить")!;
            Assert.Same(approval.AllowCommand, allow.Command);
            Assert.Equal("Отклонить", window.Button(approval.DenyCommand).Content);
            Assert.Equal("На сессию", window.Button(approval.AllowForSessionCommand).Content);
            Assert.Equal("Всегда", window.Button(approval.AllowAlwaysCommand).Content);
            window.Snapshot("home-approval");

            window.Click(allow);
            var respond = await supervisor.WaitFor(Methods.ApprovalRespond);
            await Ui.SettleAsync(app);
            Assert.Contains("\"decision\":\"allow\"", respond.Params!.Value.GetRawText());
            Assert.True(approval.IsAnswered);
            window.UpdateLayout();
            Assert.False(allow.IsEffectivelyEnabled); // ответ ушёл — не ответить дважды

            supervisor.Event("s_1", 3, "approval",
                """{"approvalId":"a_01","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","status":"resolved","decision":"allow"}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();
            var outcome = card.VisibleText("Разрешено");
            Assert.NotNull(outcome);
            Assert.Equal(Color.Parse("#7be394"), ((ISolidColorBrush)outcome!.Foreground!).Color);
            Assert.Empty(card.All<Button>(button => button.IsEffectivelyVisible)); // кнопки ушли
        });
    }

    [Fact]
    public async Task Turn_summary_process_exit_and_error_render()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            supervisor.Event("s_1", 2, "usage", """{"inputTokens":1200,"outputTokens":340}""");
            supervisor.Event("s_1", 3, "turnEnd", """{"durationMs":32000,"stopReason":"endTurn"}""");
            supervisor.Event("s_1", 4, "error", """{"code":"rate_limit","message":"429 from API","recoverable":true,"detail":"retry after 20 s"}""");
            supervisor.Event("s_1", 5, "processState", """{"state":"exited","exitCode":1,"reason":"crash","stderrTail":"node: out of memory"}""");
            await Ui.SettleAsync(app);
            window.UpdateLayout();

            var summary = Assert.Single(session.Transcript.OfType<TurnSummaryItem>()).Summary;
            Assert.StartsWith("Ход: 32 с · готово", summary);
            Assert.Contains("340 исх", summary);
            Assert.NotNull(window.VisibleText(summary)); // итог хода — строка view-model, тусклым
            Assert.NotNull(window.VisibleText("rate_limit: 429 from API"));
            Assert.NotNull(window.VisibleText("retry after 20 s"));
            Assert.NotNull(window.VisibleText("Можно продолжать"));
            Assert.NotNull(window.VisibleText("Процесс харнеса умер (код 1) — crash"));
            Assert.NotNull(window.VisibleText("node: out of memory"));
            Assert.Same(session.RestartCommand, window.Button(session.RestartCommand).Command); // «Перезапустить» в карточке
            window.Snapshot("home-exited");
        });
    }

    [Fact]
    public async Task Transcript_follows_bottom_until_user_scrolls_up()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            await SessionScenario.StartedAsync(app, window);
            var seq = 2u;
            FeedText(supervisor, ref seq, 40);
            await Settle(window, app);
            var scroll = window.Find<TranscriptView>()!.Find<ScrollViewer>()!;
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height, "транскрипт должен переполнить окно");
            Assert.True(AtBottom(scroll), "новые элементы — вниз, пока пользователь внизу");

            scroll.Offset = default; // пользователь ушёл вверх
            window.UpdateLayout();
            FeedText(supervisor, ref seq, 1);
            await Settle(window, app);
            Assert.Equal(0, scroll.Offset.Y); // не дёргаем прокрутку

            scroll.ScrollToEnd();
            window.UpdateLayout();
            FeedText(supervisor, ref seq, 1);
            await Settle(window, app);
            Assert.True(AtBottom(scroll)); // вернулся вниз — снова следуем
        });
    }

    /// <summary>Кадры «размышление + текст» по счёту — каждый кадр отдельный элемент транскрипта.</summary>
    private static void FeedText(FakeSupervisor supervisor, ref uint seq, int count)
    {
        for (var index = 0; index < count; index++)
        {
            supervisor.Event("s_1", seq++, "thinkingDelta", $$"""{"text":"думаем {{index}}"}""");
            supervisor.Event("s_1", seq++, "textDelta", $$"""{"text":"отвечаем {{index}}"}""");
        }
    }

    private static async Task Settle(MainWindow window, AppViewModel app)
    {
        await Ui.SettleAsync(app);
        Dispatcher.UIThread.RunJobs(); // отложенная прокрутка стоит с приоритетом Background
        window.UpdateLayout();
    }

    private static bool AtBottom(ScrollViewer scroll) => scroll.Extent.Height - scroll.Offset.Y - scroll.Viewport.Height < 2;
}
