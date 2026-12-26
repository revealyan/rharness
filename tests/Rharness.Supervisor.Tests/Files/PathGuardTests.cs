using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Files;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Files;

/// <summary>Безопасность путей: внутри корня — полный путь; «..», абсолютный, другая буква диска, джанкшн наружу — -32602 outsideProject.</summary>
public class PathGuardTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly TempProject _outside = new("rharness-files-outside");

    public void Dispose()
    {
        _project.Dispose();
        _outside.Dispose();
    }

    [Fact]
    public void ВнутриКорня_ПолныйПуть_ПустойПуть_Корень()
    {
        var root = PathGuard.RequireRoot(_project.Root + Path.DirectorySeparatorChar); // хвостовой разделитель не мешает

        Assert.Equal(_project.Root, root);
        Assert.Equal(_project.Full("src/sub/a.cs"), PathGuard.Resolve(root, "src/sub/a.cs"));
        Assert.Equal(_project.Full("src/a.cs"), PathGuard.Resolve(root, "./src/../src/a.cs")); // «..», остающиеся внутри, — можно
        Assert.Equal(_project.Full("..weird.cs"), PathGuard.Resolve(root, "..weird.cs")); // имя, начинающееся с двух точек, — обычное имя
        Assert.Equal(root, PathGuard.Resolve(root, ""));
        Assert.Equal(root, PathGuard.Resolve(root, null));
        Assert.Equal("src/sub/a.cs", PathGuard.Relative(root, _project.Full("src/sub/a.cs")));
        Assert.Equal("", PathGuard.Relative(root, root));
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("src/../../outside.txt")]
    [InlineData("/abs.txt")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("D:abs.txt")]
    public void ВыходЗаКорень_InvalidParamsOutsideProject(string path)
    {
        var error = Assert.Throws<RpcException>(() => PathGuard.Resolve(_project.Root, path));

        Assert.Equal((int)RpcErrorCode.InvalidParams, error.Error.Code);
        Assert.Equal(Data(("field", "path"), ("reason", "outsideProject"), ("path", path)), error.Error.Data!.Value.GetRawText());
    }

    [Fact]
    public void СоседнийКаталогСТемЖеПрефиксом_Снаружи()
    {
        using var sibling = new TempProject();
        var root = PathGuard.RequireRoot(_project.Root);

        // <temp>\rharness-files-outside\… начинается так же, как <temp>\rharness-files\…, но это другой каталог
        var relative = Path.GetRelativePath(_project.Root, _outside.Root);
        Assert.StartsWith("..", relative);
        Assert.Throws<RpcException>(() => PathGuard.Resolve(root, relative + "\\x.txt"));
    }

    [Fact]
    public void ДжанкшнНаружу_Снаружи_Внутрь_Можно()
    {
        var secret = _outside.File("secret.txt", "секрет");
        // mklink /J не требует прав; CI — windows-latest
        var outsideLink = _project.Junction("escape", _outside.Root) ?? throw new InvalidOperationException("mklink /J не удался");
        var insideLink = _project.Junction("alias", _project.Dir("real")) ?? throw new InvalidOperationException("mklink /J не удался");
        var root = PathGuard.RequireRoot(_project.Root);
        try
        {
            var error = Assert.Throws<RpcException>(() => PathGuard.Resolve(root, "escape/secret.txt"));
            Assert.Equal(Data(("field", "path"), ("reason", "outsideProject"), ("path", "escape/secret.txt")), error.Error.Data!.Value.GetRawText());
            Assert.Throws<RpcException>(() => PathGuard.Resolve(root, "escape"));
            Assert.Equal(_project.Full("alias/x.txt"), PathGuard.Resolve(root, "alias/x.txt")); // джанкшн внутрь корня — можно
        }
        finally
        {
            Directory.Delete(outsideLink); // только связь, не цель
            Directory.Delete(insideLink);
        }

        Assert.True(File.Exists(secret));
    }

    [Fact]
    public void Корень_НетПоля_InvalidParams_НетКаталога_ProjectNotFound()
    {
        Assert.Equal((int)RpcErrorCode.InvalidParams, Assert.Throws<RpcException>(() => PathGuard.RequireRoot(null)).Error.Code);
        Assert.Equal((int)RpcErrorCode.InvalidParams, Assert.Throws<RpcException>(() => PathGuard.RequireRoot("  ")).Error.Code);
        Assert.Equal(
            Data(("field", "projectPath"), ("reason", "invalid"), ("path", "bad\0path")),
            Assert.Throws<RpcException>(() => PathGuard.RequireRoot("bad\0path")).Error.Data!.Value.GetRawText());

        var missing = Path.Combine(_project.Root, "nowhere");
        var error = Assert.Throws<RpcException>(() => PathGuard.RequireExistingRoot(missing));
        Assert.Equal((int)RpcErrorCode.ProjectNotFound, error.Error.Code);
        Assert.Equal(Data(("projectPath", missing)), error.Error.Data!.Value.GetRawText());

        var file = _project.File("file.txt", "x");
        Assert.Equal((int)RpcErrorCode.ProjectNotFound, Assert.Throws<RpcException>(() => PathGuard.RequireExistingRoot(file)).Error.Code);
    }

    /// <summary>JSON без учёта порядка свойств — как его пишет <see cref="FileErrors.Data"/>.</summary>
    private static string Data(params (string Name, string Value)[] fields)
    {
        var obj = new JsonObject();
        foreach (var (name, value) in fields)
        {
            obj[name] = value;
        }

        return obj.ToJsonString();
    }
}
