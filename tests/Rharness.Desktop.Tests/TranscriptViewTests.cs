using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Tests;

/// <summary>Транскрипт главной (кадр H, features 5.1, 10.6): элементы рендерятся по типу после кадров хода. Продолжение — .Lifecycle.</summary>
public sealed partial class TranscriptViewTests : HeadlessTest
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
            Assert.NotNull(window.VisibleText("Привет")); // сообщение человека
            Assert.NotNull(window.VisibleRunText("Привет, мир")); // две дельты — один текст (Run внутри Inlines)
            Assert.Empty(window.All<TextBlock>(text => text.Text == "печатает…" && text.IsEffectivelyVisible)); // стриминг закрыт следующим элементом
            Assert.Empty(window.All<TextBlock>(text => text.Text == "Размышление · 8 с" && text.IsEffectivelyVisible)); // Normal — размышления скрыты
            Assert.NotNull(window.VisibleText("Normal")); // чип «Normal ▾» в шапке
            session.Mode.SelectedValue = "Thinking"; // выбрали режим в чипе
            window.UpdateLayout();
            var thinking = window.VisibleText("Размышление · 8 с"); // показано свёрнутым: только заголовок
            Assert.NotNull(thinking);
            Assert.Empty(window.All<TextBlock>(text => text.Text == "Сначала посмотрю тесты" && text.IsEffectivelyVisible));
            Assert.NotNull(window.VisibleText("2 шага")); // группа шагов: сводка одной строкой — «⌄ 2 шага · 300 мс · 1 файл … +2 −1»
            Assert.NotNull(window.VisibleText("300 мс · 1 файл"));
            Assert.NotNull(window.VisibleText("+2"));
            Assert.NotNull(window.VisibleText("−1"));
            var group = window.Find<ToolGroupView>()!;
            Assert.Empty(group.All<ToolStepView>(step => step.IsEffectivelyVisible)); // свёрнута

            // разворачиваем группу: строки шагов с видом и аргументом, дифф зелёным/красным с номерами
            window.Click(group.Find<ToggleButton>()!);
            window.UpdateLayout();
            Assert.True(Assert.Single(session.Transcript.OfType<ToolGroupItem>()).IsExpanded);
            Assert.NotNull(group.VisibleText("Чтение"));
            Assert.NotNull(group.VisibleText(@"C:\work\app\Program.cs"));
            Assert.NotNull(group.VisibleText("готово · 200 мс"));
            Assert.NotNull(group.VisibleText("Правка"));
            Assert.NotNull(group.VisibleText("src/App.cs"));
            Assert.NotNull(group.VisibleText("готово · 100 мс"));
            Assert.NotNull(group.VisibleText("+2"));
            Assert.NotNull(group.VisibleText("−1"));
            var diff = group.Find<DiffView>(view => view.IsEffectivelyVisible)!; // у шага чтения свой DiffView скрыт и пуст
            Assert.Equal(Color.Parse("#7be394"), BrushOf(diff, "+\tvar added = 3;"));
            Assert.Equal(Color.Parse("#ffa8a2"), BrushOf(diff, "-\tvar old = 1;"));
            Assert.NotNull(diff.VisibleText("7")); // номер строки контекста из хунка @@ -6,4 +6,5 @@
            Assert.Empty(diff.All<TextBlock>(text => text.Text is { } value && (value.StartsWith("@@") || value.StartsWith("--- ") || value.StartsWith("+++ ")) && text.IsEffectivelyVisible)); // без хунков и шапок
            // фон строки — на всю ширину: добавленная зелёное 14 % (v2 diff/add-bg #30d158), удалённая красное 15 % (#ff453a)
            var addedRow = Assert.IsType<Grid>(diff.Find<TextBlock>(text => text.Text == "+\tvar added = 3;")!.Parent);
            var addedBg = Assert.IsAssignableFrom<ISolidColorBrush>(addedRow.Background);
            Assert.Equal(Color.Parse("#30d158"), Color.FromArgb(255, addedBg.Color.R, addedBg.Color.G, addedBg.Color.B));
            Assert.True(addedBg.Color.A < 64);
            var removedRow = Assert.IsType<Grid>(diff.Find<TextBlock>(text => text.Text == "-\tvar old = 1;")!.Parent);
            var removedBg = Assert.IsAssignableFrom<ISolidColorBrush>(removedRow.Background);
            Assert.Equal(Color.Parse("#ff453a"), Color.FromArgb(255, removedBg.Color.R, removedBg.Color.G, removedBg.Color.B));
            window.Snapshot("home-session");
        });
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

    private static Color BrushOf(Avalonia.Visual root, string text)
    {
        var block = root.Find<TextBlock>(candidate => candidate.Text == text) ?? throw new InvalidOperationException("Нет строки диффа " + text);
        return ((ISolidColorBrush)block.Foreground!).Color;
    }
}
