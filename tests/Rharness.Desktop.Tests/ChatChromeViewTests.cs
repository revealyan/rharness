using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>
/// R0.4b: статус-бар под композером (features 1.23–1.25), кнопка «Импорт» внизу сайдбара и диалог (2.5), «Перенести в новую сессию»
/// в меню строки (7.3). Статус-бар: точка + «локаль · child» · лимиты · автокомпакт · контекст из usage; после <c>compactBoundary</c>
/// заметка «контекст сжат 25k → 2k». Диалог: список чужих сессий, поиск, уже импортированные тусклые, Esc закрывает.
/// </summary>
public sealed class ChatChromeViewTests : HeadlessTest
{
    private const string ForeignList =
        """{"sessions":[{"nativeId":"n-1","projectPath":"C:\\work\\alpha","title":"Рефакторинг","startedAt":"2026-12-27T10:00:00Z","lastAt":"2026-12-27T11:30:00Z","messageCount":42,"isSidechain":false,"sizeBytes":204800},{"nativeId":"n-2","projectPath":"C:\\work\\alpha","title":"Старый проект","startedAt":"2026-12-26T10:00:00Z","lastAt":"2026-12-26T10:05:00Z","messageCount":3,"isSidechain":false,"imported":true}],"importedCount":1}""";

    private const string ClosedList =
        """{"sessions":[{"sessionId":"s_fix","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"exited","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","title":"План","endReason":"closed"}]}""";

    private const string HandoffList =
        """{"sessions":[{"sessionId":"s_9","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"idle","waitingForApproval":false,"createdAt":"2026-12-28T13:00:00.000Z","title":"→ План","parentId":"s_fix"},{"sessionId":"s_fix","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"exited","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","title":"План","endReason":"closed"}]}""";

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public async Task Status_bar_shows_connection_limits_autocompact_context_and_compact_notice()
    {
        var supervisor = SessionScenario.Supervisor();
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            window.UpdateLayout();
            var bar = window.Find<StatusBarView>()!;
            Assert.Equal(28, bar.Find<Border>(border => border.Height == 28)!.Bounds.Height); // полоса 28 px (нижняя строка чата)
            Assert.NotNull(window.VisibleText("локаль · child"));
            Assert.Equal(StatusDotState.Ok, bar.Find<StatusDot>()!.State);
            Assert.NotNull(window.VisibleText("лимиты: —")); // без accounts.usage в handshake
            Assert.NotNull(window.VisibleText("автокомпакт 80 %"));
            Assert.NotNull(window.VisibleText("контекст: —"));
            Assert.Null(window.Find<TextBlock>(text => text.Text == "контекст сжат 25k → 2k"));
            window.Snapshot("r04-statusbar");

            supervisor.Event("s_1", 2, "usage", """{"inputTokens":1200,"outputTokens":340,"contextUsedTokens":84000,"contextWindowTokens":200000}""");
            supervisor.Event("s_1", 3, "compactBoundary", """{"trigger":"auto","preTokens":25421,"postTokens":1891,"durationMs":32700}""");
            supervisor.Event("s_1", 4, "turnEnd", """{"durationMs":10,"stopReason":"endTurn"}""");
            await Ui.UntilAsync(() => session.Status.HasCompactNotice);
            window.UpdateLayout();
            Assert.Equal("контекст 42%", session.Status.ContextText);
            Assert.NotNull(window.VisibleText("контекст 42%"));
            Assert.NotNull(window.VisibleText("контекст сжат 25k → 2k"));
            window.Snapshot("r04-statusbar-compacted");
        });
    }

    [Fact]
    public async Task Import_button_opens_dialog_with_rows_search_and_escape_closes()
    {
        var supervisor = SessionScenario.Supervisor(fake => fake.On(Methods.ForeignList, ForeignList));
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            window.UpdateLayout();
            var dialog = window.Find<ImportDialogView>()!;
            var card = dialog.Find<Border>(border => border.Classes.Contains("card"))!; // карточка видна, только когда Shell.Import.IsOpen
            Assert.False(card.IsEffectivelyVisible);
            var button = window.Find<Button>(candidate => candidate.Name == "ImportButton")!;
            Assert.Equal("Импорт", button.Find<TextBlock>()!.Text);
            Assert.Same(app.Shell!.OpenImportCommand, button.Command);

            window.Click(button);
            await Ui.UntilAsync(() => app.Shell.Import.HasItems);
            window.UpdateLayout();
            Assert.True(card.IsEffectivelyVisible);
            var rows = dialog.Find<ListBox>(list => list.Name == "Rows")!;
            Assert.Equal(2, rows.ItemCount);
            Assert.NotNull(window.VisibleText("Рефакторинг"));
            Assert.NotNull(window.VisibleText("Уже импортировано: 1"));
            Assert.Equal(0.55, rows.ContainerFromIndex(1)!.Find<Border>(border => border.Name == "Row")!.Opacity, 2); // импортированная — тусклая
            window.Snapshot("r04-import");

            var search = dialog.Find<TextBox>(box => box.Name == "SearchBox")!;
            Assert.True(search.IsFocused); // открылся — фокус в поиске
            search.Text = "старый"; // по имени, без учёта регистра
            await Ui.Flush();
            window.UpdateLayout();
            Assert.Equal(1, rows.ItemCount);
            search.Text = "нет такой";
            await Ui.Flush();
            window.UpdateLayout();
            Assert.True(dialog.Find<TextBlock>(text => text.Name == "NoResults")!.IsEffectivelyVisible);
            window.Snapshot("r04-import-empty");

            window.Press(Key.Escape);
            await Ui.Flush();
            Assert.False(app.Shell.Import.IsOpen);
        });
    }

    [Fact]
    public async Task Row_menu_has_handoff_and_it_opens_new_session()
    {
        var handed = false;
        var supervisor = SessionScenario.Supervisor(fake =>
        {
            fake.On(Methods.SessionList, request => RpcMessage.Success(request.Id!.Value, Json(handed ? HandoffList : ClosedList)));
            fake.On(Methods.SessionHistory, """{"events":[],"nextAfterSeq":null}""");
            fake.On(Methods.SessionHandoff, request =>
            {
                handed = true;
                return RpcMessage.Success(request.Id!.Value, Json("""{"sessionId":"s_9","model":"claude-sonnet-4-5","cwd":"C:\\work\\app","permissionMode":"default","capabilities":[]}"""));
            });
        });
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var menu = window.OpenContextMenu(window.Row("s_fix"));
            var titles = menu.All<MenuItem>().Where(item => item.IsEffectivelyVisible).Select(item => item.Header as string).ToArray();
            Assert.Equal(["Продолжить", "Переименовать", "Перенести в новую сессию", "Архивировать"], titles);
            window.Snapshot("r04-row-menu", TopLevel.GetTopLevel(menu));

            TopLevel.GetTopLevel(menu)!.Click(menu.Item("Перенести в новую сессию"));
            await Ui.UntilAsync(() => app.Shell!.ActiveSession?.SessionId == "s_9");
            await Ui.UntilAsync(() => !app.Shell!.IsHandoffRunning);
            Assert.Contains("\"sessionId\":\"s_fix\"", supervisor.Request(Methods.SessionHandoff).Params!.Value.GetRawText());
            Assert.Equal("→ План", ((SessionListItemViewModel)window.Row("s_9").DataContext!).Title);
            Assert.NotNull(window.VisibleText("→ План"));
        });
    }
}
