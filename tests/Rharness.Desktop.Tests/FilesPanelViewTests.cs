using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Rharness.Desktop.Views.Home;
using Rharness.Desktop.Views.Home.Dock;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Панель «Файлы» в dock (R0.7b, features 3.5): выключена по умолчанию, «+» включает → files/tree + files/watch; дерево строками с отступом,
/// клик по файлу → просмотр: Markdown рендер, текст моно, картинка Bitmap, PDF — «Открыть внешним»; скрытие панели — files/unwatch.</summary>
public sealed class FilesPanelViewTests : HeadlessTest
{
    public const string Tree =
        """{"root":"C:\\work\\app","truncated":false,"entries":[{"path":"README.md","kind":"file","size":812,"modifiedAt":"2026-12-20T10:00:00Z","ignored":false},{"path":"docs","kind":"dir","size":null,"modifiedAt":null,"ignored":false},{"path":"docs/ui.png","kind":"file","size":2048,"modifiedAt":"2026-12-20T10:00:00Z","ignored":false},{"path":"node_modules","kind":"dir","size":null,"modifiedAt":null,"ignored":true},{"path":"src","kind":"dir","size":null,"modifiedAt":null,"ignored":false},{"path":"src/App.cs","kind":"file","size":120,"modifiedAt":null,"ignored":false},{"path":"manual.pdf","kind":"file","size":1048576,"modifiedAt":null,"ignored":false}]}""";

    public const string Readme =
        """{"path":"README.md","size":812,"binary":false,"content":"# rharness\n\nОболочка над **CLI-агентскими харнесами**: сессия — центр, остальное — *настроить и запустить*.\n\n- файлы\n- git\n\n```cs\nvar x = 1;\n```\n\nПодробнее — в [доках](docs/protocol.md).","encoding":"utf8","truncated":false,"language":"markdown"}""";

    public const string AppCs =
        """{"path":"src/App.cs","size":120,"binary":false,"content":"using System;\n\nnamespace App;\n\npublic static class Program\n{\n    public static void Main() => Console.WriteLine(\"привет\");\n}","encoding":"utf8bom","truncated":false,"language":"csharp"}""";

    public static string Png => $$"""{"mime":"image/png","base64":"{{Convert.ToBase64String(TestPng.Render(320, 200))}}","width":320,"height":200}""";

    private static RpcMessage Ok(RpcMessage request, string json) => RpcMessage.Success(request.Id!.Value, JsonDocument.Parse(json).RootElement.Clone());

    [Fact]
    public async Task Files_panel_is_off_by_default_then_tree_preview_markdown_text_image_and_unwatch_on_hide()
    {
        var supervisor = SessionScenario.Supervisor(fake =>
        {
            fake.On(Methods.FilesTree, request => Ok(request, Tree));
            fake.On(Methods.FilesRead, request => Ok(request, Read(request).Path == "README.md" ? Readme : AppCs));
            fake.On(Methods.FilesImage, request => Ok(request, Png));
            fake.On(Methods.FilesWatch, request => Ok(request, "{}"));
            fake.On(Methods.FilesUnwatch, request => Ok(request, "{}"));
        });
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            var session = await SessionScenario.StartedAsync(app, window);
            var dock = app.Shell!.Dock;
            var files = session.Panels.Files;
            window.UpdateLayout();
            Assert.False(dock.Panel("files")!.IsVisible); // по умолчанию выключена — только в меню «+»
            Assert.False(dock.Panel("git")!.IsVisible);
            Assert.Equal(0, supervisor.Count(Methods.FilesTree)); // ничего не запрашивает, пока скрыта

            dock.Show("files"); // «+ Панель → Файлы»
            dock.Move("files", "changes"); // наверх колонки — чтобы просмотр попал в кадр
            window.UpdateLayout();
            await Ui.UntilAsync(() => supervisor.Count(Methods.FilesWatch) == 1); // панель в колонке → дерево и подписка
            Assert.Equal(@"C:\work\app", Watch(supervisor.Request(Methods.FilesWatch)).ProjectPath);
            var view = window.Find<FilesPanelView>()!;
            Assert.True(view.IsEffectivelyVisible);
            Assert.Null(dock.Panel("files")!.Subtitle); // без подзаголовка
            Assert.NotNull(view.VisibleText("app")); // корень — имя папки из tree.root
            Assert.NotNull(view.VisibleText("7 записей"));
            Assert.NotNull(view.VisibleText("README.md"));
            Assert.NotNull(view.VisibleText("812 Б"));
            Assert.NotNull(view.VisibleText("docs"));
            Assert.NotNull(view.VisibleText("manual.pdf"));
            Assert.Null(view.VisibleText("ui.png")); // каталог docs свёрнут — детей нет
            Assert.Equal(new Thickness(0), Row(view, "app").Margin); // корень — без отступа
            Assert.Equal(new Thickness(16, 0, 0, 0), Row(view, "README.md").Margin); // его дети — 16
            window.Snapshot("r07-files");

            window.Click(Row(view, "docs")); // раскрыть каталог — дети без нового запроса
            window.UpdateLayout();
            Assert.NotNull(view.VisibleText("ui.png"));
            Assert.Equal(new Thickness(32, 0, 0, 0), Row(view, "ui.png").Margin); // глубина 2
            Assert.Equal(1, supervisor.Count(Methods.FilesTree));
            window.Click(Row(view, "docs")); // свернули
            window.UpdateLayout();
            Assert.Null(view.VisibleText("ui.png"));

            window.Click(Row(view, "README.md")); // Markdown → рендер
            await Ui.UntilAsync(() => files.Preview?.Text is not null);
            window.UpdateLayout();
            Assert.Equal(FilePreviewKind.Markdown, files.Preview!.Kind);
            var markdown = view.Find<Markdown.Avalonia.MarkdownScrollViewer>()!;
            Assert.True(markdown.IsEffectivelyVisible);
            Assert.Contains("rharness", markdown.Markdown);
            window.Snapshot("r07-files-md");

            window.Click(Row(view, "docs"));
            window.UpdateLayout();
            window.Click(Row(view, "ui.png")); // картинка → Bitmap из base64
            await Ui.UntilAsync(() => files.Preview?.ImageBase64 is not null);
            window.UpdateLayout();
            var image = view.Find<Image>()!;
            Assert.True(image.IsEffectivelyVisible);
            Assert.Equal(new PixelSize(320, 200), ((Bitmap)image.Source!).PixelSize);
            Assert.False(markdown.IsEffectivelyVisible); // другие части скрыты
            image.BringIntoView();
            await Ui.Flush();
            window.UpdateLayout();
            window.Snapshot("r07-files-image");

            window.Click(Row(view, "src"));
            window.UpdateLayout();
            window.Click(Row(view, "App.cs")); // код → моно без подсветки
            await Ui.UntilAsync(() => files.Preview?.Text is not null && files.Preview.Kind == FilePreviewKind.Text);
            window.UpdateLayout();
            var text = view.Find<SelectableTextBlock>()!;
            Assert.True(text.IsEffectivelyVisible);
            Assert.Contains("Console.WriteLine", text.Text);
            Assert.Equal("csharp", files.Preview.Language);

            window.Click(Row(view, "manual.pdf")); // PDF — без чтения, кнопка «Открыть внешним»
            window.UpdateLayout();
            Assert.Equal(FilePreviewKind.Pdf, files.Preview!.Kind);
            Assert.Equal(2, supervisor.Count(Methods.FilesRead));
            Assert.NotNull(view.VisibleText("Открыть внешним"));

            // «✕» панели — подписка гаснет
            var panel = window.Find<DockPanelView>(candidate => candidate.DataContext is Rharness.Presentation.Shell.DockPanelViewModel { Key: "files" })!;
            window.Click(panel.Find<Button>(button => button.Command == dock.Panel("files")!.HideCommand)!);
            await Ui.UntilAsync(() => supervisor.Count(Methods.FilesUnwatch) >= 1);
            window.UpdateLayout();
            Assert.False(view.IsEffectivelyVisible);
        });
    }

    private static FilesWatchParams Watch(RpcMessage request) =>
        JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, ProtocolJson.Wire.FilesWatchParams)!;

    private static FilesReadParams Read(RpcMessage request) =>
        JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, ProtocolJson.Wire.FilesReadParams)!;

    /// <summary>Строка дерева по имени: кнопка-строка (отступ — её Margin).</summary>
    private static Button Row(Visual view, string name) =>
        view.Find<Button>(button => button.Classes.Contains("row") && button.DataContext is FileNodeViewModel { Name: var text } && text == name)
        ?? throw new InvalidOperationException("Строка не найдена: " + name);
}
