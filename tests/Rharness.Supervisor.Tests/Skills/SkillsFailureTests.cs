using System.Net;
using System.Text;
using Rharness.Protocol;
using Rharness.Supervisor.Tests.Mcp;
using static Rharness.Supervisor.Tests.Skills.SkillsTestSetup;

namespace Rharness.Supervisor.Tests.Skills;

/// <summary>
/// Неудачи навыков: архив без SKILL.md и запись вне каталога (..) — файлы откатаны, -32044 <c>invalidArchive</c>; источник
/// без адреса — <c>noSource</c>; индекс недоступен (-32043 http500) и не отвечает (timeout).
/// </summary>
public class SkillsFailureTests
{
    private const string OwnIndex = "https://example.com/skills/index.json";

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Неудачи_ОткатываютФайлы_ИндексНедоступен_Таймаут()
    {
        // zipball без SKILL.md: ничего не остаётся — ни витрины, ни архива, ни installed.json
        var badZip = new SkillsTestSetup(request => request.RequestUri!.AbsoluteUri == Zipball ? Bytes(Zip(("repo-1/README.md", "no skill here"))) : Respond(request));
        await RegistryAssert.ErrorAsync(() => badZip.Methods.InstallAsync(new SkillIdParams("anthropics/skills/pdf"), Ct), RpcErrorCode.SkillInstallFailed, reason: "invalidArchive");
        Assert.False(badZip.Exists(Path.Combine(badZip.SkillsRoot, "installed.json")));
        Assert.DoesNotContain(badZip.FileSystem.Files.Keys, path => path.StartsWith(badZip.SkillsRoot, StringComparison.OrdinalIgnoreCase));

        // запись архива выходит за каталог навыка (..) — архив бракуется, файл снаружи не появляется
        const string evilSkill = "---\nname: evil\n---\nx";
        var evil = OwnIndexSetup(
            """{"skills":[{"id":"evil","name":"evil","source":"https://example.com/e.zip"}]}""",
            Bytes(Zip(("evil/SKILL.md", evilSkill), ("evil/../../outside.txt", "pwn"))));
        await RegistryAssert.ErrorAsync(() => evil.Methods.InstallAsync(new SkillIdParams("evil"), Ct), RpcErrorCode.SkillInstallFailed, reason: "invalidArchive");
        Assert.DoesNotContain(evil.FileSystem.Files.Keys, path => path.EndsWith("outside.txt"));

        // источник — ни адрес, ни путь, ни owner/repo: качать нечего
        var weird = OwnIndexSetup(
            """{"skills":[{"id":"weird","name":"weird","source":"просто текст"}]}""",
            Bytes(ZipSkill("---\nname: weird\n---\n")));
        await RegistryAssert.ErrorAsync(() => weird.Methods.InstallAsync(new SkillIdParams("weird"), Ct), RpcErrorCode.SkillInstallFailed, reason: "noSource");

        var down = new SkillsTestSetup(_ => new(HttpStatusCode.InternalServerError) { Content = new StringContent("boom") });
        await RegistryAssert.ErrorAsync(() => down.Methods.RegistryAsync(new SkillsRegistryParams("x"), Ct), RpcErrorCode.SkillsRegistryUnavailable, reason: "http500");

        var hanging = new SkillsTestSetup(new McpTestSetup.HangingHandler(), timeout: TimeSpan.FromMilliseconds(30));
        await RegistryAssert.ErrorAsync(() => hanging.Methods.RegistryAsync(new SkillsRegistryParams("x"), Ct), RpcErrorCode.SkillsRegistryUnavailable, reason: "timeout");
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
}
