using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Транскрипт главной (кадр H, features 5.1, 5.3, 10.6): элементы рендерятся по типу, апрув — кнопками в канал, автопрокрутка.</summary>
public sealed class TranscriptViewTests : HeadlessTest
{
    [Fact]
    public async Task Transcript_renders_items_by_type_after_frames()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            FeedWorkflow(supervisor);
            await Ui.SettleAsync(app);
            window.UpdateLayout();

            Assert.Equal([typeof(UserMessageItem), typeof(AssistantTextItem), typeof(ThinkingItem), typeof(ToolGroupItem), typeof(ApprovalItem)],
                session.Transcript.Select(item => item.GetType()).ToArray());
            Assert.NotNull(VisibleText(window, "Привет")); // сообщение человека
            Assert.NotNull(VisibleText(window, "Привет, мир")); // две дельты — один текст
            Assert.Empty(window.All<TextBlock>(text => text.Text == "печатает…" && text.IsEffectivelyVisible)); // стриминг закрыт следующим элементом
            Assert.NotNull(VisibleText(window, "Размышление · 8 с")); // свёрнуто: только заголовок
            Assert.Empty(window.All<TextBlock>(text => text.Text == "Сначала посмотрю тесты" && text.IsEffectivelyVisible));
            Assert.NotNull(VisibleText(window, "2 шага · 300 мс · 1 файл +2 −1")); // группа шагов: сводка
            var group = window.Find<ToolGroupView>()!;
            Assert.Empty(group.All<ToolStepView>(step => step.IsEffectivelyVisible)); // свёрнута

            // разворачиваем группу: строки шагов с видом и аргументом, дифф зелёным/красным с номерами
            window.Click(group.Find<ToggleButton>()!);
            window.UpdateLayout();
            Assert.True(Assert.Single(session.Transcript.OfType<ToolGroupItem>()).IsExpanded);
            Assert.NotNull(VisibleText(group, "Чтение"));
            Assert.NotNull(VisibleText(group, @"C:\work\app\Program.cs"));
            Assert.NotNull(VisibleText(group, "готово · 200 мс"));
            Assert.NotNull(VisibleText(group, "Правка"));
            Assert.NotNull(VisibleText(group, "src/App.cs"));
            Assert.NotNull(VisibleText(group, "готово · 100 мс"));
            Assert.NotNull(VisibleText(group, "+2"));
            Assert.NotNull(VisibleText(group, "−1"));
            var diff = group.Find<DiffView>(view => view.IsEffectivelyVisible)!; // у шага чтения свой DiffView скрыт и пуст
            Assert.Equal(Color.Parse("#7be394"), BrushOf(diff, "+\tvar added = 3;"));
            Assert.Equal(Color.Parse("#ffa8a2"), BrushOf(diff, "-\tvar old = 1;"));
            Assert.NotNull(VisibleText(diff, "7")); // номер строки контекста из хунка @@ -6,4 +6,5 @@
            window.Snapshot("home-session");
        });
    }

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
            Assert.NotNull(VisibleText(card, "⚠ Разрешить команду?"));
            Assert.NotNull(VisibleText(card, "Bash"));
            Assert.NotNull(VisibleText(card, "Запустить команду: dotnet test"));
            Assert.NotNull(VisibleText(card, "{\"command\":\"dotnet test\"}")); // аргументы — код-блоком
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
            var outcome = VisibleText(card, "Разрешено");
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
            Assert.NotNull(VisibleText(window, summary)); // итог хода — строка view-model, тусклым
            Assert.NotNull(VisibleText(window, "rate_limit: 429 from API"));
            Assert.NotNull(VisibleText(window, "retry after 20 s"));
            Assert.NotNull(VisibleText(window, "Можно продолжать"));
            Assert.NotNull(VisibleText(window, "Процесс харнеса умер (код 1) — crash"));
            Assert.NotNull(VisibleText(window, "node: out of memory"));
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
            var session = await SessionScenario.StartedAsync(app, window);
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

    /// <summary>Кадры хода: текст, размышление, чтение, правка с диффом, апрув, usage (как в Presentation.Tests).</summary>
    private static void FeedWorkflow(FakeSupervisor supervisor)
    {
        supervisor.Event("s_1", 2, "textDelta", """{"text":"Привет, "}""");
        supervisor.Event("s_1", 3, "textDelta", """{"text":"мир"}""");
        supervisor.Event("s_1", 4, "thinkingDelta", """{"text":"Сначала посмотрю тесты"}""");
        supervisor.Event("s_1", 5, "thinkingEnd", """{"durationMs":8000}""");
        supervisor.Event("s_1", 6, "toolStart", """{"toolCallId":"tc_1","name":"Read","input":{"file_path":"C:\\work\\app\\Program.cs"}}""");
        supervisor.Event("s_1", 7, "toolEnd", """{"toolCallId":"tc_1","output":"…","isError":false,"durationMs":200}""");
        supervisor.Event("s_1", 8, "toolStart", """{"toolCallId":"tc_2","name":"Edit","input":{"file_path":"src/App.cs"}}""");
        supervisor.Event("s_1", 9, "fileEdit", $$"""{"toolCallId":"tc_2","path":"src/App.cs","addLines":2,"delLines":1,"diff":"{{SessionScenario.AppCsDiff}}"}""");
        supervisor.Event("s_1", 10, "toolEnd", """{"toolCallId":"tc_2","output":"ok","isError":false,"durationMs":100}""");
        supervisor.Event("s_1", 11, "approval",
            """{"approvalId":"a_01","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","status":"pending"}""");
        supervisor.Event("s_1", 12, "usage", """{"inputTokens":1200,"outputTokens":340,"contextUsedTokens":19540,"contextWindowTokens":200000}""");
    }

    private static TextBlock? VisibleText(Visual root, string text) =>
        root.Find<TextBlock>(block => block.Text == text && block.IsEffectivelyVisible);

    private static Color BrushOf(Visual root, string text)
    {
        var block = root.Find<TextBlock>(candidate => candidate.Text == text) ?? throw new InvalidOperationException("Нет строки диффа " + text);
        return ((ISolidColorBrush)block.Foreground!).Color;
    }

    private static bool AtBottom(ScrollViewer scroll) => scroll.Extent.Height - scroll.Offset.Y - scroll.Viewport.Height < 2;
}
