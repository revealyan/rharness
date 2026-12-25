using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Настройки · Харнесы и Окружение (features 2.1–2.2, 3.1–3.3): каталог → статусы; установка с прогрессом 0→100 и ошибки текстом; env/detect → список.</summary>
public partial class SettingsViewModelTests
{
    private const string Installed =
        """{"harness":{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":[]}}""";

    [Fact]
    public async Task Харнесы_КаталогИСтатусы_УстановкаСПрогрессомОт0До100()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeNotInstalled);
            s.On(Methods.HarnessesInstall, r =>
            {
                s.Notify(Methods.HarnessesInstallProgress, """{"harness":"claude","phase":"download","receivedBytes":0,"totalBytes":200}""");
                s.Notify(Methods.HarnessesInstallProgress, """{"harness":"claude","phase":"download","receivedBytes":100,"totalBytes":200,"message":"зеркало npm"}""");
                s.Notify(Methods.HarnessesInstallProgress, """{"harness":"codex","phase":"verify"}"""); // чужой — клиент отфильтрует
                s.Notify(Methods.HarnessesInstallProgress, """{"harness":"claude","phase":"verify"}""");
                s.Notify(Methods.HarnessesInstallProgress, """{"harness":"claude","phase":"unpack"}""");
                s.Notify(Methods.HarnessesInstallProgress, """{"harness":"claude","phase":"runtime"}""");
                return FakeSupervisor.Ok(r, Installed);
            });
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Harnesses;
        var claude = Assert.Single(tab.Harnesses);
        Assert.Equal(("Claude Code", "2.1.354", "не установлен", "121 КБ"), (claude.Title, claude.CatalogVersion, claude.StateText, claude.SizeText));
        Assert.True(claude.InstallCommand.CanExecute);

        var seen = new List<int?>();
        claude.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(claude.ProgressPercent))
            {
                seen.Add(claude.ProgressPercent);
            }
        };
        var changed = 0;
        tab.Changed += () => changed++;

        var installing = claude.InstallCommand.ExecuteAsync();
        Assert.True(claude.IsInstalling);
        Assert.False(claude.InstallCommand.CanExecute);
        await installing;

        Assert.Equal([0, 45, 90, 95, 99, 100], seen);
        Assert.Equal((HarnessState.Installed, "установлен · 2.1.354", "готово", 100), (claude.State, claude.StateText, claude.PhaseText, claude.ProgressPercent));
        Assert.Null(claude.Error);
        Assert.Null(claude.ProgressMessage);
        Assert.Null(tab.Error);
        Assert.Equal("claude", PresentationTest.Params(supervisor.Request(Methods.HarnessesInstall), ProtocolJson.Wire.HarnessesInstallParams).Harness);
        Assert.True(changed >= 2); // начало и конец установки — «готово» пересчитывается
        await app.ReadinessRefresh;
    }

    [Fact]
    public async Task Харнесы_ОшибкаУстановки_СыройТекстСети()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeNotInstalled);
            s.On(Methods.HarnessesInstall, r =>
            {
                s.Notify(Methods.HarnessesInstallProgress, """{"harness":"claude","phase":"download","receivedBytes":10,"totalBytes":100}""");
                return FakeSupervisor.Fail(r, (int)RpcErrorCode.HarnessInstallFailed, "harness install failed",
                    """{"harness":"claude","phase":"download","detail":"ECONNRESET 54.93.1.1:443"}""");
            });
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var claude = Assert.Single(app.Settings!.Harnesses.Harnesses);

        await claude.InstallCommand.ExecuteAsync();

        Assert.False(claude.IsInstalling);
        Assert.Null(claude.ProgressPercent);
        Assert.Equal("Установка не удалась: ECONNRESET 54.93.1.1:443", claude.Error);
        Assert.Equal(HarnessState.NotInstalled, claude.State);
        Assert.True(claude.InstallCommand.CanExecute); // можно повторить
    }

    [Fact]
    public async Task Харнесы_Установленный_НеПредлагаетУстановку_УстаревшийПредлагает()
    {
        await using var supervisor = new FakeSupervisor(s =>
            s.On(Methods.HarnessesStatus, """{"harnesses":[{"name":"claude","state":"installedOutdated","installedVersion":"2.1.229","capabilities":[]}]}"""));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var claude = Assert.Single(app.Settings!.Harnesses.Harnesses);
        Assert.Equal("устарел · 2.1.229 → 2.1.354", claude.StateText);
        Assert.True(claude.InstallCommand.CanExecute);

        supervisor.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        await app.Settings!.Harnesses.RefreshAsync();
        Assert.False(claude.InstallCommand.CanExecute);
    }

    [Fact]
    public async Task Окружение_Обнаружить_ИмяВерсияПутьЧтоДаёт()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.EnvDetect,
            """{"tools":[{"name":"git","found":true,"version":"2.53","path":"C:\\git\\git.exe","purpose":"для диффов и worktree"},{"name":"uv","found":false,"purpose":"python","installHint":"winget install uv"}]}"""));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Environment;

        await tab.DetectCommand.ExecuteAsync();

        Assert.Null(tab.Error);
        Assert.Equal("Найдено: 1 из 2", tab.Summary);
        Assert.Equal(("git · 2.53 · C:\\git\\git.exe", "для диффов и worktree", "2.53"), (tab.Tools[0].Summary, tab.Tools[0].Purpose, tab.Tools[0].Version));
        Assert.Equal(("uv · не найден — winget install uv", "не найден"), (tab.Tools[1].Summary, tab.Tools[1].StatusText));
        Assert.Equal(2, supervisor.Count(Methods.EnvDetect)); // Refresh при подключении + Detect
    }
}
