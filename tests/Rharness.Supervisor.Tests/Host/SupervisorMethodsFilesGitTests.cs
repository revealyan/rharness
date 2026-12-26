using System.Text.Json;
using Rharness.Protocol;
using Rharness.Supervisor.Files;
using Rharness.Supervisor.Git;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Files;
using Rharness.Supervisor.Tests.Git;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// Регистрация <c>files/*</c> и <c>git/*</c> в реестре (R0.7): без блоков — заглушки NOT_SUPPORTED, с блоками — настоящие
/// обработчики (дерево и чтение на временном проекте, статус — через фейковый git), обязательные поля — -32602, слежение шлёт
/// <c>files/changed</c> через исходящие вызовы — та же проводка, что в Program.cs.
/// </summary>
public class SupervisorMethodsFilesGitTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private const string NotARepo = "fatal: not a git repository (or any of the parent directories): .git\n";

    [Fact]
    public async Task БезБлоков_ВсеМетоды_NotSupported()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();
        var names = SupervisorMethods.FilesMethodNames.Concat(SupervisorMethods.GitMethodNames);

        foreach (var method in names)
        {
            var response = await router.CallAsync(2, method);
            Assert.Equal((int)RpcErrorCode.NotSupported, response!.Error!.Code);
        }

        Assert.Equal(10, names.Count());
        Assert.Contains(Methods.FilesTree, names);
        Assert.Contains(Methods.GitBranches, names);
    }

    [Fact]
    public async Task СБлоками_ДеревоЧтение_СтатусНеРепозиторий_ОбязательныеПоля()
    {
        using var project = new TempProject();
        project.File("README.md", "# привет");
        var setup = new ResourcesTestSetup();
        var launcher = new FakeGitLauncher { OnLaunch = _ => (128, string.Empty, NotARepo) };
        var runner = new GitRunner(() => "git", launcher);
        await using var files = new FilesMethods(new FileTree(runner), new FileWatchers((_, _) => Task.CompletedTask));
        var router = SupervisorMethods.CreateRouter(setup.Sessions.Manager, setup.Accounts, setup.HarnessMethods, setup.Detector.Detector, null, files, new GitMethods(runner));
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);
        var root = Quote(project.Root);

        var tree = await router.CallAsync(2, Methods.FilesTree, $$"""{"projectPath":{{root}}}""");
        Assert.Null(tree!.Error);
        Assert.Equal("README.md", Assert.Single(tree.Result(ProtocolJson.Wire.FilesTreeResult).Entries).Path);

        var read = await router.CallAsync(3, Methods.FilesRead, $$"""{"projectPath":{{root}},"path":"README.md"}""");
        Assert.Null(read!.Error);
        Assert.Equal("# привет", read.Result(ProtocolJson.Wire.FilesReadResult).Content);

        var status = await router.CallAsync(4, Methods.GitStatus, $$"""{"projectPath":{{root}}}""");
        Assert.Equal((int)RpcErrorCode.NotARepository, status!.Error!.Code);
        Assert.Contains("\"reason\":\"notARepository\"", status.Error.Data!.Value.GetRawText());

        foreach (var (method, parms, field) in new[]
        {
            (Methods.FilesTree, "{}", "projectPath"),
            (Methods.FilesRead, $$"""{"projectPath":{{root}}}""", "path"),
            (Methods.FilesImage, $$"""{"projectPath":{{root}}}""", "path"),
            (Methods.GitShow, $$"""{"projectPath":{{root}}}""", "hash"),
        })
        {
            var response = await router.CallAsync(5, method, parms);
            Assert.Equal((int)RpcErrorCode.InvalidParams, response!.Error!.Code);
            Assert.Contains($"\"field\":\"{field}\"", response.Error.Data!.Value.GetRawText());
        }
    }

    [Fact]
    public async Task Слежение_ИзменениеФайла_УведомлениеFilesChangedВКанал()
    {
        using var project = new TempProject();
        project.File("a.txt", "1");
        var output = new StringWriter();
        var outbound = new OutboundCalls(new RpcWriter(output));
        await using var files = new FilesMethods(
            new FileTree(new GitRunner(() => null, new FakeGitLauncher())),
            new FileWatchers(outbound.NotifyFilesChangedAsync, TimeSpan.FromMilliseconds(50)));
        var setup = new ResourcesTestSetup();
        var router = SupervisorMethods.CreateRouter(setup.Sessions.Manager, setup.Accounts, setup.HarnessMethods, setup.Detector.Detector, null, files, new GitMethods(new GitRunner(() => null, new FakeGitLauncher())));
        await router.HandleAsync(HostTest.Decode(HostTest.Initialize), Ct);

        var watch = await router.CallAsync(2, Methods.FilesWatch, $$"""{"projectPath":{{Quote(project.Root)}}}""");
        Assert.Null(watch!.Error);
        project.File("b.txt", "2");

        var deadline = DateTime.UtcNow.AddSeconds(10);
        RpcMessage? frame;
        do
        {
            await Task.Delay(50, Ct);
            frame = RpcFraming.DecodeAll(output.ToString()).FirstOrDefault(m => m.Method == Methods.FilesChanged);
        }
        while (frame is null && DateTime.UtcNow < deadline);

        Assert.NotNull(frame);
        var changed = frame.Params!.Value.Deserialize(ProtocolJson.Wire.FilesChangedNotification)!;
        Assert.Equal(project.Root, changed.ProjectPath);
        Assert.Contains("b.txt", changed.Paths);

        var unwatch = await router.CallAsync(3, Methods.FilesUnwatch, $$"""{"projectPath":{{Quote(project.Root)}}}""");
        Assert.Null(unwatch!.Error);
    }

    /// <summary>Путь в JSON-строку (обратные косые черты экранированы) — через source-gen, отражение выключено.</summary>
    private static string Quote(string path) => JsonSerializer.Serialize(path, ProtocolJson.Wire.String);
}
