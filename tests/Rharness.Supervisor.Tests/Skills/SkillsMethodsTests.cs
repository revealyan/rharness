using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Skills;
using Rharness.Supervisor.Tests.Mcp;
using static Rharness.Supervisor.Tests.Skills.SkillsTestSetup;

namespace Rharness.Supervisor.Tests.Skills;

/// <summary>
/// Навыки: индекс skills.sh (живой формат поиска, кэш 5 минут, свой индекс без поиска — фильтруем сами), установка из zipball
/// репозитория — выбирается нужный навык, имя из frontmatter, витрина <c>skills\.claude\skills\</c> под <c>--add-dir</c>;
/// toggle убирает/возвращает каталог из архива без сети, remove — всё; локальный каталог и zip как источник; ошибки
/// -32041/-32043/-32044/-32602 и откат файлов.
/// </summary>
public class SkillsMethodsTests
{
    private const string OwnIndex = "https://example.com/skills/index.json";

    private const string OwnIndexJson =
        """{"skills":[{"id":"rh-check","name":"rh-check","description":"Проверка rharness","version":"1.0.0","author":"rharness","source":"https://example.com/skills/rh-check.zip"},{"id":"other","name":"other","description":"ничего"}]}""";

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Индекс_SkillsSh_ЖивойФормат_Кэш_СвойИндексФильтруетСам()
    {
        var setup = new SkillsTestSetup(request => request.RequestUri!.AbsoluteUri == OwnIndex
            ? new(HttpStatusCode.OK) { Content = new StringContent(OwnIndexJson, Encoding.UTF8, "application/json") }
            : Respond(request));
        var entries = await setup.Methods.RegistryAsync(new SkillsRegistryParams("pdf"), Ct);
        Assert.Equal(
            [("anthropics/skills/pdf", "pdf", "anthropics", "anthropics/skills"), ("vercel-labs/json-render/react-pdf", "react-pdf", "vercel-labs", "vercel-labs/json-render")],
            entries.Select(e => (e.Id, e.Name, e.Author, e.Source)).ToArray());
        var request = Assert.Single(setup.Http.Requests);
        Assert.Equal(("https://skills.sh/api/search?q=pdf", "application/json"), (request.Uri, request.Headers["accept"]));

        await setup.Methods.RegistryAsync(new SkillsRegistryParams("pdf"), Ct);
        Assert.Single(setup.Http.Requests); // кэш

        setup.Now += TimeSpan.FromMinutes(6);
        setup.RegistryJson = """{"url":"https://example.com/skills/index.json"}"""; // свой индекс без {query}
        var own = await setup.Methods.RegistryAsync(new SkillsRegistryParams("проверк"), Ct);
        Assert.Equal(OwnIndex, setup.Http.Requests[1].Uri);
        Assert.Equal("rh-check", Assert.Single(own).Id);
        Assert.Equal(("Проверка rharness", "1.0.0", "rharness", "https://example.com/skills/rh-check.zip"), (own[0].Description, own[0].Version, own[0].Author, own[0].Source));
        Assert.Equal(2, (await setup.Methods.RegistryAsync(new SkillsRegistryParams(), Ct)).Length); // без запроса — весь индекс
    }

    [Fact]
    public async Task УстановкаИзZipball_НужныйНавык_Frontmatter_Витрина_Список()
    {
        var setup = new SkillsTestSetup();
        var installed = await setup.Methods.InstallAsync(new SkillIdParams("anthropics/skills/pdf"), Ct);

        Assert.Equal(("pdf", "Work with PDF files", true, "anthropics/skills"), (installed.Name, installed.Description, installed.Enabled, installed.Source));
        Assert.Equal(Zipball, setup.Http.Requests[^1].Uri);
        var view = setup.ViewPath("anthropics/skills/pdf");
        Assert.Equal(Path.Combine(setup.SkillsRoot, ".claude", "skills", "anthropics__skills__pdf"), view);
        Assert.Equal(PdfSkill, setup.Text(Path.Combine(view, "SKILL.md")));
        Assert.Equal("print('pdf')", setup.Text(Path.Combine(view, "scripts", "read.py")));
        Assert.False(setup.Exists(Path.Combine(view, "README.md"))); // соседние файлы репозитория не трогаем
        Assert.True(setup.Exists(Path.Combine(setup.SkillsRoot, "archives", "anthropics__skills__pdf.zip")));
        Assert.Equal(setup.SkillsRoot, setup.Block.AddDirPathIfEnabled());

        var listed = Assert.Single((await setup.Methods.ListAsync(new EmptyResult(), Ct)).Skills);
        Assert.Equal(("anthropics/skills/pdf", view, "anthropics/skills"), (listed.Id, listed.Path, listed.Source));
        var record = JsonNode.Parse(setup.Text(Path.Combine(setup.SkillsRoot, "installed.json")))!["skills"]![0]!;
        Assert.Equal(("pdf", "pdf", true), (record["name"]!.GetValue<string>(), record["prefer"]!.GetValue<string>(), record["enabled"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Toggle_УбираетИВозвращаетКаталогБезСети_RemoveУдаляетВсё_Ошибки()
    {
        var setup = new SkillsTestSetup();
        await setup.Methods.InstallAsync(new SkillIdParams("anthropics/skills/pdf"), Ct);
        var requests = setup.Http.Requests.Count;
        var archive = Path.Combine(setup.SkillsRoot, "archives", "anthropics__skills__pdf.zip");

        var off = await setup.Methods.ToggleAsync(new SkillsToggleParams("anthropics/skills/pdf", false), Ct);
        Assert.Equal((false, (string?)null), (off.Enabled, off.Path));
        Assert.False(setup.Exists(setup.ViewPath("anthropics/skills/pdf")));
        Assert.Null(setup.Block.AddDirPathIfEnabled()); // включённых нет — --add-dir не подаём
        Assert.True(setup.Exists(archive));

        var on = await setup.Methods.ToggleAsync(new SkillsToggleParams("anthropics/skills/pdf", true), Ct);
        Assert.Equal((true, setup.ViewPath("anthropics/skills/pdf")), (on.Enabled, on.Path));
        Assert.Equal(PdfSkill, setup.Text(Path.Combine(on.Path!, "SKILL.md")));
        Assert.Equal(requests, setup.Http.Requests.Count); // из архива, без сети

        Assert.Equal(new EmptyResult(), await setup.Methods.RemoveAsync(new SkillIdParams("anthropics/skills/pdf"), Ct));
        Assert.False(setup.Exists(setup.ViewPath("anthropics/skills/pdf")));
        Assert.False(setup.Exists(archive));
        Assert.Empty((await setup.Methods.ListAsync(new EmptyResult(), Ct)).Skills);

        await AssertError(() => setup.Methods.RemoveAsync(new SkillIdParams("anthropics/skills/nope"), Ct), RpcErrorCode.RegistryItemNotFound, kind: "skill");
        await AssertError(() => setup.Methods.ToggleAsync(new SkillsToggleParams("anthropics/skills/pdf"), Ct), RpcErrorCode.InvalidParams, field: "enabled");
        await AssertError(() => setup.Methods.InstallAsync(new SkillIdParams(""), Ct), RpcErrorCode.InvalidParams, field: "id");
        await AssertError(() => setup.Methods.InstallAsync(new SkillIdParams("bad id"), Ct), RpcErrorCode.SkillInstallFailed, reason: "invalidId");
    }

    [Fact]
    public async Task Источники_ЛокальныйКаталог_LokальныйZip_HttpZip_МногострочноеОписание()
    {
        const string index =
            """{"skills":[{"id":"rh-dir","name":"rh-dir","description":"Из каталога","source":"C:\\sources\\rh-dir"},{"id":"rh-zip","name":"rh-zip","source":"C:\\sources\\rh.zip"},{"id":"rh-http","name":"rh-http","description":"По адресу","version":"2.0","source":"https://example.com/skills/rh-http.zip"}]}""";
        var setup = new SkillsTestSetup(request => request.RequestUri!.AbsoluteUri == OwnIndex
            ? new(HttpStatusCode.OK) { Content = new StringContent(index, Encoding.UTF8, "application/json") }
            : Bytes(ZipSkill("---\nname: rh-http\ndescription: >\n  Многострочное\n  описание\n---\nтело\n")));
        setup.RegistryJson = """{"url":"https://example.com/skills/index.json"}""";
        setup.FileSystem.CreateDirectory(@"C:\sources\rh-dir");
        setup.FileSystem.WriteAllText(@"C:\sources\rh-dir\SKILL.md", "---\nname: rh-dir\ndescription: Из каталога\n---\nкаталог\n");
        using (var zip = setup.FileSystem.OpenWrite(@"C:\sources\rh.zip"))
        {
            var bytes = ZipSkill("---\nname: 'rh-zip'\n---\nzip\n", "pkg/skill/");
            zip.Write(bytes, 0, bytes.Length);
        }

        var fromDirectory = await setup.Methods.InstallAsync(new SkillIdParams("rh-dir"), Ct);
        Assert.Equal(("rh-dir", setup.ViewPath("rh-dir")), (fromDirectory.Name, fromDirectory.Path));
        Assert.Contains("каталог", setup.Text(Path.Combine(fromDirectory.Path!, "SKILL.md")));

        var fromZip = await setup.Methods.InstallAsync(new SkillIdParams("rh-zip"), Ct);
        Assert.Equal(("rh-zip", "---\nname: 'rh-zip'\n---\nzip\n"), (fromZip.Name, setup.Text(Path.Combine(fromZip.Path!, "SKILL.md"))));

        var fromHttp = await setup.Methods.InstallAsync(new SkillIdParams("rh-http"), Ct);
        Assert.Equal(("rh-http", "Многострочное описание", "2.0", "https://example.com/skills/rh-http.zip"), (fromHttp.Name, fromHttp.Description, fromHttp.Version, fromHttp.Source));
        Assert.Equal("https://example.com/skills/rh-http.zip", setup.Http.Requests[^1].Uri);
        Assert.Equal(setup.SkillsRoot, setup.Block.AddDirPathIfEnabled());
        Assert.Equal(3, (await setup.Methods.ListAsync(new EmptyResult(), Ct)).Skills.Count);
    }

    [Fact]
    public async Task Неудачи_ОткатываютФайлы_ИндексНедоступен_Таймаут()
    {
        // zipball без SKILL.md: ничего не остаётся — ни витрины, ни архива, ни installed.json
        var badZip = new SkillsTestSetup(request => request.RequestUri!.AbsoluteUri == Zipball ? Bytes(Zip(("repo-1/README.md", "no skill here"))) : Respond(request));
        await AssertError(() => badZip.Methods.InstallAsync(new SkillIdParams("anthropics/skills/pdf"), Ct), RpcErrorCode.SkillInstallFailed, reason: "invalidArchive");
        Assert.False(badZip.Exists(Path.Combine(badZip.SkillsRoot, "installed.json")));
        Assert.DoesNotContain(badZip.FileSystem.Files.Keys, path => path.StartsWith(badZip.SkillsRoot, StringComparison.OrdinalIgnoreCase));

        // запись архива выходит за каталог навыка (..) — архив бракуется, файл снаружи не появляется
        const string evilSkill = "---\nname: evil\n---\nx";
        var evil = OwnIndexSetup(
            """{"skills":[{"id":"evil","name":"evil","source":"https://example.com/e.zip"}]}""",
            Bytes(Zip(("evil/SKILL.md", evilSkill), ("evil/../../outside.txt", "pwn"))));
        await AssertError(() => evil.Methods.InstallAsync(new SkillIdParams("evil"), Ct), RpcErrorCode.SkillInstallFailed, reason: "invalidArchive");
        Assert.DoesNotContain(evil.FileSystem.Files.Keys, path => path.EndsWith("outside.txt"));

        // источник — ни адрес, ни путь, ни owner/repo: качать нечего
        var weird = OwnIndexSetup(
            """{"skills":[{"id":"weird","name":"weird","source":"просто текст"}]}""",
            Bytes(ZipSkill("---\nname: weird\n---\n")));
        await AssertError(() => weird.Methods.InstallAsync(new SkillIdParams("weird"), Ct), RpcErrorCode.SkillInstallFailed, reason: "noSource");

        var down = new SkillsTestSetup(_ => new(HttpStatusCode.InternalServerError) { Content = new StringContent("boom") });
        await AssertError(() => down.Methods.RegistryAsync(new SkillsRegistryParams("x"), Ct), RpcErrorCode.SkillsRegistryUnavailable, reason: "http500");

        var hanging = new SkillsTestSetup(new McpTestSetup.HangingHandler(), timeout: TimeSpan.FromMilliseconds(30));
        await AssertError(() => hanging.Methods.RegistryAsync(new SkillsRegistryParams("x"), Ct), RpcErrorCode.SkillsRegistryUnavailable, reason: "timeout");
    }

    /// <summary>Свой индекс (index.json) и один ответ на все остальные адреса (архивы).</summary>
    private static SkillsTestSetup OwnIndexSetup(string indexJson, HttpResponseMessage archive)
    {
        var setup = new SkillsTestSetup(request => request.RequestUri!.AbsoluteUri == OwnIndex
            ? new(HttpStatusCode.OK) { Content = new StringContent(indexJson, Encoding.UTF8, "application/json") }
            : archive);
        setup.RegistryJson = """{"url":"https://example.com/skills/index.json"}""";
        return setup;
    }

    private static async Task AssertError(Func<Task> call, RpcErrorCode code, string? reason = null, string? field = null, string? kind = null)
    {
        var error = await Assert.ThrowsAsync<RpcException>(call);
        Assert.Equal((int)code, error.Error.Code);
        var data = error.Error.Data!.Value.GetRawText();
        if (reason is not null)
        {
            Assert.Contains($"\"reason\":\"{reason}\"", data);
        }

        if (field is not null)
        {
            Assert.Contains($"\"field\":\"{field}\"", data);
        }

        if (kind is not null)
        {
            Assert.Contains($"\"kind\":\"{kind}\"", data);
        }
    }
}
