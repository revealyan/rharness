using Rharness.Client;
using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Первый запуск (features 0.1–0.3): баннер «ничего не настроено», пока нет рабочего аккаунта с установленным харнесом;
/// уходит сам, когда они появляются (изменения в настройках пересчитывают «готово»). Навигация. Ошибки соединения.
/// </summary>
public partial class AppViewModelTests
{
    /// <summary>Фабрика, которую тест переключает на другого фиктивного супервизора (Reconnect).</summary>
    private sealed class SwitchableFactory : ISupervisorFactory
    {
        public ISupervisorFactory Inner { get; set; } = null!;

        public Task<SupervisorClient> CreateAsync(CancellationToken ct = default) => Inner.CreateAsync(ct);
    }

    [Fact]
    public async Task ПервыйЗапуск_БаннерПокаНетРабочегоАккаунтаИХарнеса_УходитКогдаОниЕсть()
    {
        var configured = false;
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.AccountsList, request => FakeSupervisor.Ok(request, configured ? SettingsViewModelTests.Accounts : """{"accounts":[]}"""));
            s.On(Methods.HarnessesStatus, request => FakeSupervisor.Ok(request, configured ? FakeSupervisor.ClaudeInstalled : FakeSupervisor.ClaudeNotInstalled));
            s.On(Methods.AccountsDetect, SettingsViewModelTests.Accounts);
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        Assert.True(app.IsOnHome);
        Assert.False(app.IsConfigured);
        Assert.True(app.ShowFirstRunBanner);
        Assert.Equal("Ничего не настроено: нет аккаунта.", app.FirstRunMessage);

        // аккаунты обнаружили (изменение в настройках) — «готово» пересчиталось само; в кэше супервизора по-прежнему пусто
        await app.Settings!.Accounts.DetectCommand.ExecuteAsync();
        await app.ReadinessRefresh;
        Assert.True(app.ShowFirstRunBanner);
        Assert.Equal("Ничего не настроено: нет аккаунта.", app.FirstRunMessage);

        // проверили — рабочий; харнеса всё ещё нет
        supervisor.On(Methods.AccountsList, SettingsViewModelTests.Accounts);
        await app.RefreshReadinessAsync();
        Assert.True(app.ShowFirstRunBanner);
        Assert.Equal("Ничего не настроено: харнес не установлен.", app.FirstRunMessage);

        // установили харнес (в настройках) — баннер уходит сам, без пересчёта руками
        configured = true;
        await app.Settings!.Harnesses.InstallAsync("claude");
        await app.ReadinessRefresh;
        Assert.True(app.IsConfigured);
        Assert.False(app.ShowFirstRunBanner);
        Assert.Null(app.NotConfiguredReason);
        Assert.Equal(["claude"], app.Shell!.NewSession().Composer.Harness.Options.Select(option => option.Value).ToArray());
    }

    [Fact]
    public async Task Навигация_НастройкиИГлавная_КнопкаБаннераОткрываетАккаунты_БаннерЗакрывается()
    {
        await using var supervisor = new FakeSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        Assert.True(app.ShowFirstRunBanner);

        await app.GoToSettingsCommand.ExecuteAsync();
        Assert.True(app.IsOnSettings);
        Assert.Equal(app.Settings!.Accounts, app.Settings.SelectedTab);

        await app.GoHomeCommand.ExecuteAsync();
        Assert.True(app.IsOnHome);

        await app.OpenSettingsCommand.ExecuteAsync();
        Assert.True(app.IsOnSettings);

        await app.DismissBannerCommand.ExecuteAsync();
        Assert.False(app.ShowFirstRunBanner); // пустая главная без баннера (feature 0.2)
        Assert.False(app.IsConfigured);
    }

    [Fact]
    public async Task ПодключениеНеУдалось_ТекстОшибки_ПереподключениеКДругомуСупервизору()
    {
        var broken = new FakeSupervisor(s => s.On(Methods.Initialize, request => FakeSupervisor.Fail(request, -32603, "boom", """{"detail":"внутренняя"}""")));
        var factory = new SwitchableFactory { Inner = new FakeSupervisorFactory(broken) };
        await using var app = new AppViewModel(factory, SynchronousDispatcher.Instance);

        await app.ConnectAsync(PresentationTest.Ct);
        Assert.Equal(ConnectionState.Failed, app.ConnectionState);
        Assert.Equal("Внутренняя ошибка супервизора.", app.ConnectionError);
        Assert.Null(app.Shell);
        Assert.False(app.ShowFirstRunBanner);

        await using var healthy = new FakeSupervisor();
        factory.Inner = new FakeSupervisorFactory(healthy);
        await app.ReconnectAsync();
        Assert.Equal(ConnectionState.Connected, app.ConnectionState);
        Assert.Null(app.ConnectionError);
        Assert.NotNull(app.Shell);
    }

    [Fact]
    public async Task ФабрикаБросила_ТекстИсключенияВConnectionError()
    {
        await using var app = new AppViewModel(new ThrowingFactory("rharness-supervisor.exe не найден"), SynchronousDispatcher.Instance);

        await app.ConnectAsync(PresentationTest.Ct);

        Assert.Equal((ConnectionState.Failed, "rharness-supervisor.exe не найден"), (app.ConnectionState, app.ConnectionError));
    }

    [Fact]
    public async Task СупервизорВышел_СоединениеFailedСКодомИStderr_ОболочкаОчищена()
    {
        await using var supervisor = new FakeSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        Assert.NotNull(app.Shell);

        supervisor.Close(exitCode: 3, stderrTail: "crash");
        await PresentationTest.UntilAsync(() => app.ConnectionState == ConnectionState.Failed);

        Assert.Equal("Супервизор вышел (код 3). stderr: crash", app.ConnectionError);
        Assert.False(app.IsConnected);
        Assert.Null(app.Shell);
        Assert.Null(app.Settings);
        Assert.False(app.IsConfigured);
    }
}
