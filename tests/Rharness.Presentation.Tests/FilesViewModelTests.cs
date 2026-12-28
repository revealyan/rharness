using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Панель «Файлы» (R0.7b): активация → files/tree + files/watch, дерево ленивое (дети при раскрытии), клик → files/read / files/image,
/// files/changed → перечитка с сохранением раскрытых и просмотр изменённого, деактивация → files/unwatch, ошибки (-32009, -32022, -32023).</summary>
public class FilesViewModelTests
{
    private const string Tree =
        """{"root":"C:\\work\\app","truncated":false,"entries":[{"path":"README.md","kind":"file","size":812,"modifiedAt":"2026-12-20T10:00:00Z","ignored":false},{"path":"docs","kind":"dir","size":null,"modifiedAt":null,"ignored":false},{"path":"docs/ui.png","kind":"file","size":2048,"modifiedAt":"2026-12-20T10:00:00Z","ignored":false},{"path":"docs/deep","kind":"dir","size":null,"modifiedAt":null,"ignored":false},{"path":"docs/deep/x.md","kind":"file","size":30,"modifiedAt":null,"ignored":false},{"path":"node_modules","kind":"dir","size":null,"modifiedAt":null,"ignored":true},{"path":"src","kind":"dir","size":null,"modifiedAt":null,"ignored":false},{"path":"src/App.cs","kind":"file","size":120,"modifiedAt":null,"ignored":false},{"path":"manual.pdf","kind":"file","size":1048576,"modifiedAt":null,"ignored":false},{"path":"clip.mp4","kind":"file","size":9999999,"modifiedAt":null,"ignored":false}]}""";

    private const string Readme =
        """{"path":"README.md","size":812,"binary":false,"content":"# Привет\n\nТекст **README**.","encoding":"utf8","truncated":false,"language":"markdown"}""";

    private const string AppCs =
        """{"path":"src/App.cs","size":120,"binary":false,"content":"using System;\n","encoding":"utf8bom","truncated":false,"language":"csharp"}""";

    private const string Png =
        """{"mime":"image/png","base64":"iVBORw0KGgo=","width":320,"height":200}""";

    [Fact]
    public async Task Активация_ДеревоЛенивое_Просмотр_Подписка_Деактивация()
    {
        var external = new FakeExternalFiles();
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.FilesTree, Tree);
            s.On(Methods.FilesRead, request => PresentationTest.Params(request, ProtocolJson.Wire.FilesReadParams).Path == "README.md"
                ? FakeSupervisor.Ok(request, Readme) : FakeSupervisor.Ok(request, AppCs));
            s.On(Methods.FilesImage, Png);
            s.On(Methods.FilesWatch, "{}");
            s.On(Methods.FilesUnwatch, "{}");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var files = new FilesViewModel(app.Client!, SynchronousDispatcher.Instance, () => @"C:\work\app", external.Open);
        Assert.False(files.IsLoaded);
        Assert.True(files.HasProject);

        files.Activate();
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.FilesWatch) == 1);
        var watch = PresentationTest.Params(supervisor.Request(Methods.FilesWatch), ProtocolJson.Wire.FilesWatchParams);
        Assert.Equal(@"C:\work\app", watch.ProjectPath);
        Assert.Equal(1, supervisor.Count(Methods.FilesTree));
        Assert.True(files.IsLoaded);
        var root = Assert.Single(files.Roots); // один корень — папка проекта
        Assert.True(root.IsExpanded);
        Assert.Equal("app", root.Name); // имя корня — последняя папка tree.root
        Assert.Equal(["README.md", "docs", "node_modules", "src", "manual.pdf", "clip.mp4"], root.Children.Select(node => node.Path).ToArray());
        Assert.Equal([FileEntryKind.File, FileEntryKind.Directory, FileEntryKind.Directory, FileEntryKind.Directory, FileEntryKind.File, FileEntryKind.File], root.Children.Select(node => node.Kind).ToArray());
        Assert.Equal("812 Б", root.Children[0].SizeText);
        Assert.True(root.Children[2].Ignored); // node_modules — под .gitignore, тусклый
        var docs = root.Children[1];
        Assert.False(docs.ChildrenBuilt); // лениво: детей нет, пока не раскрыли
        Assert.Empty(docs.Children);
        Assert.Equal(1, docs.Depth);
        Assert.Equal("10 записей", files.StatusText);

        files.Toggle(docs); // первое раскрытие — дети из плоского списка, без нового запроса
        Assert.True(docs.IsExpanded);
        Assert.True(docs.ChildrenBuilt);
        Assert.Equal(["docs/ui.png", "docs/deep"], docs.Children.Select(node => node.Path).ToArray());
        Assert.Equal(1, supervisor.Count(Methods.FilesTree));
        files.Toggle(docs);
        Assert.False(docs.IsExpanded);
        files.Open(root.Children[0]); // клик по файлу — просмотр Markdown (files/read)
        await PresentationTest.UntilAsync(() => files.Preview?.Text is not null);
        Assert.Same(root.Children[0], files.Selected);
        var readme = files.Preview!;
        Assert.Equal(("README.md", FilePreviewKind.Markdown, "# Привет\n\nТекст **README**.", "markdown", false), (readme.Path, readme.Kind, readme.Text, readme.Language, readme.Truncated));
        var read = PresentationTest.Params(supervisor.Request(Methods.FilesRead), ProtocolJson.Wire.FilesReadParams);
        Assert.Equal((@"C:\work\app", "README.md"), (read.ProjectPath, read.Path));

        files.Toggle(root.Children[3]); // src — раскрыли, теперь App.cs доступен
        await files.ShowPreviewAsync(root.Children[3].Children[0]);
        Assert.Equal(("src/App.cs", FilePreviewKind.Text, "using System;\n", "csharp"), (files.Preview!.Path, files.Preview.Kind, files.Preview.Text, files.Preview.Language));

        await files.ShowPreviewAsync(docs.Children[0]); // docs/ui.png — картинка через files/image
        Assert.Equal(("docs/ui.png", FilePreviewKind.Image, "iVBORw0KGgo=", "image/png"), (files.Preview!.Path, files.Preview.Kind, files.Preview.ImageBase64, files.Preview.Mime));
        Assert.Equal("docs/ui.png", PresentationTest.Params(supervisor.Request(Methods.FilesImage), ProtocolJson.Wire.FilesImageParams).Path);

        await files.ShowPreviewAsync(root.Children[4]); // PDF — без чтения, «открыть внешним»
        Assert.Equal((FilePreviewKind.Pdf, true, null), (files.Preview!.Kind, files.Preview.OpensExternally, files.Preview.Text));
        Assert.Equal(2, supervisor.Count(Methods.FilesRead));
        await files.ShowPreviewAsync(root.Children[5]); // mp4 — то же
        Assert.Equal(FilePreviewKind.Media, files.Preview!.Kind);

        files.OpenExternal("manual.pdf"); // вид: кнопка «Открыть внешним»
        Assert.Equal((@"C:\work\app", "manual.pdf"), external.Opened.Single());
        files.OpenExternal(""); // корень — сам проект
        Assert.Equal((@"C:\work\app", ""), external.Opened[1]);

        files.Deactivate();
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.FilesUnwatch) == 1);
    }

    [Fact]
    public async Task Изменения_ПеречитываютДерево_РаскрытыеСохраняются_ПросмотрОбновляется()
    {
        var tree = Tree;
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.FilesTree, request => FakeSupervisor.Ok(request, tree));
            s.On(Methods.FilesRead, request => FakeSupervisor.Ok(request, PresentationTest.Params(request, ProtocolJson.Wire.FilesReadParams).Path == "README.md" ? Readme : AppCs));
            s.On(Methods.FilesWatch, "{}");
            s.On(Methods.FilesUnwatch, "{}");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var files = new FilesViewModel(app.Client!, SynchronousDispatcher.Instance, () => "C:\\work\\app");
        files.Activate();
        await PresentationTest.UntilAsync(() => files.IsLoaded);
        var docs = files.Roots[0].Children[1];
        files.Toggle(docs);
        files.Toggle(docs.Children[1]); // docs/deep — тоже раскрыт (два уровня сохранятся)
        Assert.Equal("docs/deep/x.md", docs.Children[1].Children[0].Path);
        files.Open(files.Roots[0].Children[0]);
        await PresentationTest.UntilAsync(() => files.Preview?.Text is not null);

        tree = Tree.Replace("docs/deep/x.md", "docs/deep/y.md").Replace("\"size\":812", "\"size\":900"); // файл переименовали, README изменили
        supervisor.Notify(Methods.FilesChanged, """{"projectPath":"C:\\work\\app","paths":["README.md","docs/deep/y.md"]}""");
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.FilesTree) == 2 && supervisor.Count(Methods.FilesRead) == 2);
        Assert.True(files.Roots[0].Children[1].IsExpanded); // раскрытый каталог остался раскрытым — дети пересобраны
        Assert.True(files.Roots[0].Children[1].Children[1].IsExpanded); // и вложенный тоже
        Assert.Equal("docs/deep/y.md", files.Roots[0].Children[1].Children[1].Children[0].Path);
        Assert.Same(files.Roots[0].Children[0], files.Selected); // выбранная строка — та же по пути
        Assert.NotNull(files.Preview); // README изменился — просмотр перечитан

        supervisor.Notify(Methods.FilesChanged, """{"projectPath":"C:\\work\\app","paths":[]}"""); // слишком много изменений — тоже перечитываем
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.FilesTree) == 3 && supervisor.Count(Methods.FilesRead) == 3); // и показанный файл — заново (неизвестно, что поменялось)

        supervisor.Notify(Methods.FilesChanged, """{"projectPath":"C:\\other","paths":["README.md"]}"""); // чужой проект — игнор
        await Task.Delay(50, PresentationTest.Ct);
        Assert.Equal(3, supervisor.Count(Methods.FilesTree));

        files.Deactivate(); // после деактивации изменения не применяются
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.FilesUnwatch) == 1);
        supervisor.Notify(Methods.FilesChanged, """{"projectPath":"C:\\work\\app","paths":["README.md"]}""");
        await Task.Delay(50, PresentationTest.Ct);
        Assert.Equal(3, supervisor.Count(Methods.FilesTree));
    }

    [Fact]
    public async Task Ошибки_ПроектНеНайден_ФайлИсчез_СлишкомБольшой_БезПроекта()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.FilesTree, request => PresentationTest.Params(request, ProtocolJson.Wire.FilesTreeParams).ProjectPath == "C:\\nope"
                ? FakeSupervisor.Fail(request, (int)RpcErrorCode.ProjectNotFound, "project not found", """{"projectPath":"C:\\nope"}""")
                : FakeSupervisor.Ok(request, Tree));
            s.On(Methods.FilesRead, request => FakeSupervisor.Fail(request, (int)RpcErrorCode.FileNotFound, "file not found", """{"path":"README.md"}"""));
            s.On(Methods.FilesImage, request => FakeSupervisor.Fail(request, (int)RpcErrorCode.FileTooLarge, "file too large", """{"path":"docs/ui.png","size":99999999,"maxBytes":10485760}"""));
            s.On(Methods.FilesWatch, "{}");
            s.On(Methods.FilesUnwatch, "{}");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var files = new FilesViewModel(app.Client!, SynchronousDispatcher.Instance, () => "C:\\work\\app");
        files.Activate();
        await PresentationTest.UntilAsync(() => files.IsLoaded);
        var root = files.Roots[0];
        await files.ShowPreviewAsync(root.Children[0]);
        await PresentationTest.UntilAsync(() => files.Preview?.Error is not null);
        Assert.Equal("Файл исчез: README.md", files.Preview!.Error);
        files.Toggle(root.Children[1]);
        await files.ShowPreviewAsync(root.Children[1].Children[0]);
        await PresentationTest.UntilAsync(() => files.Preview?.Error is not null);
        Assert.Equal("Файл больше 10 МБ — по каналу не передаётся.", files.Preview!.Error);

        var missing = new FilesViewModel(app.Client!, SynchronousDispatcher.Instance, () => "C:\\nope");
        missing.Activate(); // папки нет — строка ошибки, дерево пустое
        await PresentationTest.UntilAsync(() => missing.HasError);
        Assert.StartsWith("Папка проекта не найдена", missing.StatusText);
        Assert.Empty(missing.Roots);

        var noProject = new FilesViewModel(app.Client!, SynchronousDispatcher.Instance, () => null);
        noProject.Activate(); // без проекта — ничего не запрашивает, приглашение
        Assert.False(noProject.HasProject);
        await Task.Delay(30, PresentationTest.Ct);
        Assert.Equal(1, supervisor.Count(Methods.FilesWatch)); // без проекта не подписались
        Assert.Equal(2, supervisor.Count(Methods.FilesTree)); // два дерева: рабочий проект и «C:\nope»
    }

    /// <summary>R0.12c (находка R0.7b): папка появилась в черновике после того, как панель уже показана — вид должен убрать строку
    /// «Выберите папку проекта…»: <c>HasProject</c> вычисляемое, уведомление поднимает <c>Reset</c> (его зовёт <c>Rebind</c>).</summary>
    [Fact]
    public void HasProject_Уведомляется_ПриСменеПапки()
    {
        string? path = null;
        var files = new FilesViewModel(null, SynchronousDispatcher.Instance, () => path);
        Assert.False(files.HasProject);
        var changed = new List<string?>();
        files.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        path = @"C:\work\app";
        files.Rebind();
        Assert.True(files.HasProject);
        Assert.Contains(nameof(FilesViewModel.HasProject), changed);
    }

    [Fact]
    public void ВидФайла_ПоРасширению()
    {
        Assert.Equal(FilePreviewKind.Image, FileKinds.KindOf("docs/ui.PNG")); // без учёта регистра
        Assert.Equal(FilePreviewKind.Image, FileKinds.KindOf("logo.svg"));
        Assert.Equal(FilePreviewKind.Pdf, FileKinds.KindOf("manual.pdf"));
        Assert.Equal(FilePreviewKind.Media, FileKinds.KindOf("a/b/clip.webm"));
        Assert.Equal(FilePreviewKind.Media, FileKinds.KindOf("voice.mp3"));
        Assert.Equal(FilePreviewKind.Markdown, FileKinds.KindOf("README.md"));
        Assert.Equal(FilePreviewKind.Markdown, FileKinds.KindOf("docs.mdx"));
        Assert.Equal(FilePreviewKind.Text, FileKinds.KindOf("src/App.cs"));
        Assert.Equal(FilePreviewKind.Text, FileKinds.KindOf("Makefile")); // без расширения
        Assert.Equal(FilePreviewKind.Text, FileKinds.KindOf(".gitignore")); // имя из точки — не расширение
        Assert.Equal(string.Empty, FileKinds.ExtensionOf("Makefile"));
        Assert.Equal(".cs", FileKinds.ExtensionOf("src/App.CS"));
    }
}
