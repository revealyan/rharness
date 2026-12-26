using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>
/// R0.7: <c>FilesApi</c> и <c>GitApi</c> поверх фасада — методы ходят с нужными params (необязательные null-поля не пишутся),
/// ответы читаются в DTO, ошибки канала пробрасываются; уведомление <c>files/changed</c> — в <see cref="FilesApi.Changed"/>
/// и <see cref="SupervisorClient.FilesChanged"/>.
/// </summary>
public class FilesGitApiTests
{
    private const string Root = """{"projectPath":"C:\\work\\app"}""";

    private const string Commit =
        """{"hash":"0123456789abcdef0123456789abcdef01234567","shortHash":"0123456","parents":[],"author":"A","authoredAt":"2026-12-26T10:00:00Z","subject":"s","stats":{"additions":1,"deletions":0,"files":1}}""";

    private const string Diff =
        """{"files":[{"oldPath":null,"newPath":"b.txt","binary":false,"hunks":[{"oldStart":0,"oldCount":0,"newStart":1,"newCount":2,"lines":[{"kind":"add","text":"one","newNumber":1},{"kind":"add","text":"two","newNumber":2}]}]}],"additions":2,"deletions":0}""";

    [Fact]
    public async Task Files_Методы_ПараметрыИРезультаты()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.FilesTree, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"root":"C:\\work\\app","entries":[{"path":"src","kind":"dir"},{"path":"README.md","kind":"file","size":12,"ignored":false}],"truncated":false}""")));
            s.On(Methods.FilesRead, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"path":"README.md","size":3,"binary":false,"content":"# hi","encoding":"utf8Bom","language":"markdown"}""")));
            s.On(Methods.FilesImage, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"mime":"image/png","base64":"iVBORw0KGgo=","width":1,"height":1}""")));
            s.On(Methods.FilesWatch, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
            s.On(Methods.FilesUnwatch, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var tree = await client.Files.TreeAsync(@"C:\work\app", ct: ClientTest.Ct);
        Assert.Equal([FileKind.Dir, FileKind.File], tree.Entries.Select(e => e.Kind));
        Assert.True(ClientTest.SameJson(ClientTest.Element(Root), ClientTest.Params(supervisor.Request(Methods.FilesTree))));

        var read = await client.Files.ReadAsync(@"C:\work\app", "README.md", maxBytes: 4096, ct: ClientTest.Ct);
        Assert.Equal((FileEncoding.Utf8Bom, "markdown"), (read.Encoding, read.Language));
        Assert.Equal("""{"projectPath":"C:\\work\\app","path":"README.md","maxBytes":4096}""", ParamsText(supervisor, Methods.FilesRead));

        var image = await client.Files.ImageAsync(@"C:\work\app", "logo.png", ct: ClientTest.Ct);
        Assert.Equal(("image/png", 1, 1), (image.Mime, image.Width, image.Height));
        Assert.DoesNotContain("maxWidth", ParamsText(supervisor, Methods.FilesImage));

        await client.Files.WatchAsync(@"C:\work\app", ClientTest.Ct);
        await client.Files.UnwatchAsync(@"C:\work\app", ClientTest.Ct);
        Assert.Equal([Methods.FilesWatch, Methods.FilesUnwatch], supervisor.Requests.Select(r => r.Method).Where(m => m is Methods.FilesWatch or Methods.FilesUnwatch));
    }

    [Fact]
    public async Task Files_ОшибкаКанала_ПробрасываетсяСДанными()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.FilesImage, r => RpcMessage.Failure(r.Id!.Value,
            new RpcError((int)RpcErrorCode.FileTooLarge, "file too large", ClientTest.Element("""{"path":"big.png","size":11000000,"maxBytes":10485760}""")))));
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var error = await Assert.ThrowsAsync<RpcException>(() => client.Files.ImageAsync(@"C:\work\app", "big.png", ct: ClientTest.Ct));
        Assert.Equal((int)RpcErrorCode.FileTooLarge, error.Code);
        Assert.Contains("\"maxBytes\":10485760", error.Details!.Value.GetRawText());
    }

    [Fact]
    public async Task FilesChanged_ОдноСобытиеВApiИФасаде()
    {
        await using var supervisor = new FakeSupervisor();
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        var fromApi = new List<FilesChangedNotification>();
        var fromFacade = new List<FilesChangedNotification>();
        client.Files.Changed += fromApi.Add;
        client.FilesChanged += fromFacade.Add;

        supervisor.Notify(Methods.FilesChanged, """{"projectPath":"C:\\work\\app","paths":["src/a.cs","README.md"]}""");
        supervisor.Notify(Methods.FilesChanged, """{"projectPath":"C:\\work\\app","paths":[]}""");
        await ClientTest.BarrierAsync(client);

        Assert.Equal(2, fromApi.Count);
        Assert.Equal(["src/a.cs", "README.md"], fromApi[0].Paths);
        Assert.Empty(fromApi[1].Paths); // слишком много изменений — оболочка перечитывает дерево
        Assert.Same(fromApi[0], fromFacade[0]);
        Assert.Same(fromApi[1], fromFacade[1]);
    }

    [Fact]
    public async Task Git_Методы_ПараметрыИРезультаты()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.GitStatus, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"branch":"main","upstream":"origin/main","ahead":1,"behind":0,"changes":[{"path":"a.txt","status":"modified","staged":false},{"path":"r2.txt","status":"renamed","staged":true,"oldPath":"r1.txt"}]}""")));
            s.On(Methods.GitDiff, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Diff)));
            s.On(Methods.GitLog, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element($$"""{"commits":[{{Commit}}],"nextCursor":"0123456789abcdef0123456789abcdef01234567"}""")));
            s.On(Methods.GitShow, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element($$"""{"commit":{{Commit}},"diff":{{Diff}}}""")));
            s.On(Methods.GitBranches, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"current":"main","detached":false,"branches":[{"name":"main","upstream":null,"ahead":null,"behind":null,"current":true,"tip":"0123456","lastCommitAt":"2026-12-26T10:00:00Z","subject":"s"}]}""")));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var status = await client.Git.StatusAsync(@"C:\work\app", ClientTest.Ct);
        Assert.Equal(("main", "origin/main", 1, 0), (status.Branch, status.Upstream, status.Ahead, status.Behind));
        Assert.Equal((FileStatus.Renamed, true, "r1.txt"), (status.Changes[1].Status, status.Changes[1].Staged, status.Changes[1].OldPath));
        Assert.True(ClientTest.SameJson(ClientTest.Element(Root), ClientTest.Params(supervisor.Request(Methods.GitStatus))));

        var diff = await client.Git.DiffAsync(@"C:\work\app", "b.txt", staged: true, contextLines: 0, ct: ClientTest.Ct);
        var file = Assert.Single(diff.Files);
        Assert.Null(file.OldPath);
        Assert.Equal([("add", "one", 1), ("add", "two", 2)], file.Hunks[0].Lines.Select(l => (l.Kind.ToString().ToLowerInvariant(), l.Text, l.NewNumber)));
        Assert.Equal("""{"projectPath":"C:\\work\\app","path":"b.txt","staged":true,"contextLines":0}""", ParamsText(supervisor, Methods.GitDiff));

        var log = await client.Git.LogAsync(@"C:\work\app", limit: 3, cursor: "abc", ct: ClientTest.Ct);
        Assert.Equal("0123456789abcdef0123456789abcdef01234567", log.NextCursor);
        Assert.Equal("""{"projectPath":"C:\\work\\app","limit":3,"cursor":"abc"}""", ParamsText(supervisor, Methods.GitLog));

        var show = await client.Git.ShowAsync(@"C:\work\app", "0123456", ct: ClientTest.Ct);
        Assert.Equal((2, 0, "s"), (show.Diff.Additions, show.Diff.Deletions, show.Commit.Subject));
        Assert.Equal("""{"projectPath":"C:\\work\\app","hash":"0123456"}""", ParamsText(supervisor, Methods.GitShow));

        var branches = await client.Git.BranchesAsync(@"C:\work\app", ClientTest.Ct);
        Assert.True(Assert.Single(branches.Branches).Current);
        Assert.True(ClientTest.SameJson(ClientTest.Element(Root), ClientTest.Params(supervisor.Request(Methods.GitBranches))));
    }

    /// <summary>Сырой JSON params — порядок свойств как пишет DTO (camelCase, null-поля опущены).</summary>
    private static string ParamsText(FakeSupervisor supervisor, string method) => supervisor.Request(method).Params!.Value.GetRawText();
}
