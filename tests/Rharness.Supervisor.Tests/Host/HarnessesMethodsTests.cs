using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;
using Rharness.Supervisor.Host;
using Rharness.Supervisor.Tests.Harnesses;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>
/// harnesses/* на фейках (HarnessTestSetup: «архив» Node на 200 КБ, npm кладёт точку входа): catalog → claude и codex с
/// закреплёнными версиями; status — не установлен / установлен / устаревшая; install codex — тем же установщиком; install → прогресс уведомлениями по порядку
/// download → verify → unpack → runtime, готово → installed; ошибка → HARNESS_INSTALL_FAILED с хвостом; параллельная → SUPERVISOR_BUSY.
/// </summary>
public class HarnessesMethodsTests
{
    private const string InstallClaude = """{"harness":"claude"}""";

    [Fact]
    public async Task Catalog_ДваХарнесаСЗакреплённымиВерсиями()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.HarnessesCatalog);

        Assert.Equal(
            """{"harnesses":[{"name":"claude","title":"Claude Code","version":"2.1.354"},{"name":"codex","title":"Codex","version":"0.180.0"}]}""",
            response!.Result!.Value.GetRawText());
    }

    [Fact]
    public async Task Status_НичегоНеУстановлено_NotInstalledПоОбоим()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.HarnessesStatus);

        Assert.Equal(
            """{"harnesses":[{"name":"claude","state":"notInstalled","capabilities":[]},{"name":"codex","state":"notInstalled","capabilities":[]}]}""",
            response!.Result!.Value.GetRawText());
    }

    [Theory]
    [InlineData("2.1.354", HarnessState.Installed)]
    [InlineData("2.1.229", HarnessState.InstalledOutdated)]
    public async Task Status_Установленный_ВерсияИТочкаВхода(string installed, HarnessState state)
    {
        var setup = new ResourcesTestSetup();
        setup.Harnesses.InstallClaudeVersion(installed);
        var router = await setup.InitializedRouterAsync();

        var status = Assert.Single(
            (await router.CallAsync(2, Methods.HarnessesStatus))!.Result(ProtocolJson.Wire.HarnessesStatusResult).Harnesses,
            h => h.Name == "claude");

        Assert.Equal(("claude", state, installed), (status.Name, status.State, status.InstalledVersion));
        Assert.Equal(
            Path.Combine(HarnessTestSetup.Root, "harnesses", "claude", installed, HarnessCatalog.ClaudeCodeEntryPoint),
            status.Path);
        Assert.Empty(status.Capabilities);
    }

    [Fact]
    public async Task Install_НезнакомыйХарнес_HarnessUnknown()
    {
        var router = await new ResourcesTestSetup().InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.HarnessesInstall, """{"harness":"gemini"}""");

        Assert.Equal((int)RpcErrorCode.HarnessUnknown, response!.Error!.Code);
    }

    [Fact]
    public async Task Install_ПрогрессУведомленияПоПорядку_ГотовоУстановлен()
    {
        var setup = new ResourcesTestSetup();
        var router = await setup.InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.HarnessesInstall, InstallClaude);

        Assert.Null(response!.Error);
        var result = response.Result(ProtocolJson.Wire.HarnessesInstallResult);
        Assert.Equal(HarnessState.Installed, result.Harness.State);
        Assert.Equal("2.1.354", result.Harness.InstalledVersion);
        // статус после установки — тот же, что вернул install
        var status = (await router.CallAsync(3, Methods.HarnessesStatus))!.Result(ProtocolJson.Wire.HarnessesStatusResult);
        Assert.Equal(result.Harness, Assert.Single(status.Harnesses, h => h.Name == "claude"));
        Assert.Equal(HarnessState.NotInstalled, Assert.Single(status.Harnesses, h => h.Name == "codex").State); // Codex не тронут

        var progress = setup.Notifications(Methods.HarnessesInstallProgress, ProtocolJson.Wire.InstallProgressNotification);
        Assert.Equal([InstallPhase.Download, InstallPhase.Verify, InstallPhase.Unpack, InstallPhase.Runtime], progress.Select(p => p.Phase).Distinct());
        Assert.All(progress, p => Assert.Equal("claude", p.Harness));
        Assert.Equal(0L, progress[0].ReceivedBytes);
        Assert.Equal((long?)HarnessTestSetup.NodeZipBytes.Length, progress[0].TotalBytes);
        Assert.Equal(
            [InstallPhase.Verify, InstallPhase.Unpack, InstallPhase.Runtime, InstallPhase.Runtime],
            progress.TakeLast(4).Select(p => p.Phase));
        Assert.EndsWith("установлен", progress[^1].Message);
    }

    [Fact]
    public async Task Install_Codex_ТотЖеУстановщик_ПакетИТочкаВходаCodex()
    {
        var setup = new ResourcesTestSetup();
        var router = await setup.InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.HarnessesInstall, """{"harness":"codex"}""");

        Assert.Null(response!.Error);
        var result = response.Result(ProtocolJson.Wire.HarnessesInstallResult);
        Assert.Equal(("codex", HarnessState.Installed, "0.180.0"), (result.Harness.Name, result.Harness.State, result.Harness.InstalledVersion));
        Assert.Equal(
            Path.Combine(HarnessTestSetup.Root, "harnesses", "codex", "0.180.0", HarnessCatalog.CodexEntryPoint),
            result.Harness.Path);
        var request = Assert.Single(setup.Harnesses.Runner.Requests);
        Assert.Equal("@openai/codex@0.180.0", request.Arguments[^1]);
        Assert.All(
            setup.Notifications(Methods.HarnessesInstallProgress, ProtocolJson.Wire.InstallProgressNotification),
            p => Assert.Equal("codex", p.Harness));
    }

    [Fact]
    public async Task Install_ОшибкаСети_HarnessInstallFailedСПричинойИХвостом()
    {
        var handler = FakeHttpMessageHandler.Throwing(
            new HttpRequestException("Нет связи с nodejs.org", new SocketException((int)SocketError.HostUnreachable)));
        var setup = new ResourcesTestSetup(handler);
        var router = await setup.InitializedRouterAsync();

        var response = await router.CallAsync(2, Methods.HarnessesInstall, InstallClaude);

        Assert.Equal((int)RpcErrorCode.HarnessInstallFailed, response!.Error!.Code);
        var data = JsonNode.Parse(response.Error.Data!.Value.GetRawText())!;
        Assert.Equal("claude", data["harness"]!.GetValue<string>());
        Assert.Contains("Не удалось скачать Node", data["reason"]!.GetValue<string>());
        Assert.Contains("Нет связи с nodejs.org", data["reason"]!.GetValue<string>());
        // хвост — сообщения вложенных исключений (текст сокета, локализованный), а не внешняя причина
        Assert.False(string.IsNullOrWhiteSpace(data["outputTail"]!.GetValue<string>()));
        Assert.DoesNotContain("Не удалось скачать Node", data["outputTail"]!.GetValue<string>());
        Assert.Null(setup.Harnesses.Versions.GetCurrent("claude"));
        Assert.DoesNotContain(InstallPhase.Verify, setup.Notifications(Methods.HarnessesInstallProgress, ProtocolJson.Wire.InstallProgressNotification).Select(p => p.Phase));
    }

    [Fact]
    public async Task Install_Параллельная_SupervisorBusy()
    {
        var setup = new ResourcesTestSetup();
        var npm = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        setup.Harnesses.Runner.OnRun = async request =>
        {
            var result = await npm.Task;
            setup.Harnesses.FileSystem.WriteAllText(Path.Combine(request.WorkingDirectory, HarnessCatalog.ClaudeCodeEntryPoint), "@echo off");
            return result;
        };
        var router = await setup.InitializedRouterAsync();

        var install = router.CallAsync(2, Methods.HarnessesInstall, InstallClaude);
        await setup.WaitUntilAsync(() => setup.Harnesses.Runner.Requests.Count == 1, TestContext.Current.CancellationToken);
        var busy = await router.CallAsync(3, Methods.HarnessesInstall, InstallClaude);
        Assert.Equal((int)RpcErrorCode.SupervisorBusy, busy!.Error!.Code);
        Assert.Equal("""{"operation":"harnesses/install"}""", busy.Error.Data!.Value.GetRawText());

        npm.SetResult(new ProcessResult(0, "added 1 package", string.Empty));
        var response = await install;
        Assert.Equal(HarnessState.Installed, response!.Result(ProtocolJson.Wire.HarnessesInstallResult).Harness.State);
        Assert.Single(setup.Harnesses.Runner.Requests);
    }
}
