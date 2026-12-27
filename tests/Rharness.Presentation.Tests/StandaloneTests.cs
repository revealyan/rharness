using Rharness.Client;
using Rharness.Presentation.Settings;
using Rharness.Presentation.Updates;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// R0.5b: фабрика по настройке <see cref="ClientSettings.SupervisorMode"/> — сначала подключение к работающему, затем запуск
/// и попытки; откат на потомка с записью в лог; режим child — сразу потомок. Разрыв канала с отдельным супервизором —
/// <see cref="ConnectionState.Lost"/> и переподключение; перед обновлением — <c>supervisor/shutdown</c>. Вкладка «Общие» — чип.
/// </summary>
public class StandaloneTests
{
    private static SupervisorClient Standalone(FakeSupervisor supervisor) => new(supervisor.Transport, mode: SupervisorMode.Standalone);

    private static async Task<SupervisorClient> ConnectStandaloneAsync(FakeSupervisor supervisor)
    {
        var client = Standalone(supervisor);
        await client.ConnectAsync(PresentationTest.Ct);
        return client;
    }

    private sealed class Probes
    {
        public int Attaches;

        public int Spawns;

        public int Children;

        public List<string> Log { get; } = [];

        public FakeSupervisor Supervisor { get; set; } = null!;
        public int FailFirst { get; set; }

        public StandaloneOrChildSupervisorFactory Factory(ClientSettings settings) =>
            StandaloneOrChildSupervisorFactory.ForTest(new MemoryClientSettingsStore(settings), Attach, Spawn, Child, Log.Add);

        private Task<SupervisorClient> Attach(CancellationToken ct)
        {
            Attaches++;
            return Attaches <= FailFirst
                ? Task.FromException<SupervisorClient>(new TimeoutException("пайпов нет"))
                : ConnectStandaloneAsync(Supervisor);
        }

        private void Spawn() => Spawns++;

        private async Task<SupervisorClient> Child(CancellationToken ct)
        {
            Children++;
            var client = new SupervisorClient(Supervisor.Transport); // потомок: режим по транспорту
            await client.ConnectAsync(ct);
            return client;
        }
    }

    [Fact]
    public async Task Фабрика_Standalone_УжеРаботает_ПодключаетсяБезЗапуска()
    {
        await using var supervisor = new FakeSupervisor();
        var probes = new Probes { Supervisor = supervisor };
        var client = await probes.Factory(new ClientSettings()).CreateAsync(PresentationTest.Ct);
        await using (client)
        {
            Assert.Equal(SupervisorMode.Standalone, client.Mode);
        }

        Assert.Equal((1, 0, 0), (probes.Attaches, probes.Spawns, probes.Children));
        Assert.Empty(probes.Log);
    }

    [Fact]
    public async Task Фабрика_Standalone_НетПайпов_Запуск_Попытки_Подключился()
    {
        await using var supervisor = new FakeSupervisor();
        var probes = new Probes { Supervisor = supervisor, FailFirst = 3 }; // нет → запуск → ещё две неудачи → третья попытка
        var client = await probes.Factory(new ClientSettings()).CreateAsync(PresentationTest.Ct);
        await using (client)
        {
            Assert.Equal(SupervisorMode.Standalone, client.Mode);
        }

        Assert.Equal((4, 1, 0), (probes.Attaches, probes.Spawns, probes.Children));
        Assert.Empty(probes.Log);
    }

    [Fact]
    public async Task Фабрика_Standalone_НеОтветил_ОткатНаПотомка_ЗаписьВЛог()
    {
        await using var supervisor = new FakeSupervisor();
        var probes = new Probes { Supervisor = supervisor, FailFirst = int.MaxValue };
        var client = await probes.Factory(new ClientSettings()).CreateAsync(PresentationTest.Ct);
        await using (client)
        {
            Assert.Equal(SupervisorMode.Child, client.Mode);
        }

        Assert.Equal((1 + StandaloneOrChildSupervisorFactory.SpawnRetries, 1, 1), (probes.Attaches, probes.Spawns, probes.Children));
        Assert.Contains(probes.Log, line => line.Contains("за 10 попыток") && line.Contains("потомком"));
    }

    [Fact]
    public async Task Фабрика_Standalone_ЗапускНеУдался_ОткатНаПотомка()
    {
        await using var supervisor = new FakeSupervisor();
        var log = new List<string>();
        var factory = StandaloneOrChildSupervisorFactory.ForTest(new MemoryClientSettingsStore(),
            _ => Task.FromException<SupervisorClient>(new TimeoutException("нет")), () => throw new InvalidOperationException("exe не найден"),
            _ => ConnectStandaloneAsync(supervisor), log.Add);
        var client = await factory.CreateAsync(PresentationTest.Ct);
        await using (client)
        {
            Assert.NotNull(client.Supervisor);
        }

        Assert.Single(log);
        Assert.Contains("не удалось запустить", log[0]);
    }

    [Fact]
    public async Task Фабрика_Child_СразуПотомок_БезПайпов()
    {
        await using var supervisor = new FakeSupervisor();
        var probes = new Probes { Supervisor = supervisor, FailFirst = int.MaxValue };
        var client = await probes.Factory(new ClientSettings { SupervisorMode = SupervisorMode.Child }).CreateAsync(PresentationTest.Ct);
        await using (client)
        {
            Assert.Equal(SupervisorMode.Child, client.Mode);
        }

        Assert.Equal((0, 0, 1), (probes.Attaches, probes.Spawns, probes.Children));
    }

    [Fact]
    public async Task РазрывСОтдельнымСупервизором_Lost_ПереподключениеКТомуЖеПайпу()
    {
        await using var first = new FakeSupervisor();
        await using var second = new FakeSupervisor(); // «тот же супервизор»: новый транспорт, тот же адрес
        var probes = new Probes { Supervisor = first };
        var settings = new MemoryClientSettingsStore();
        await using var app = new AppViewModel(probes.Factory(settings.Settings), SynchronousDispatcher.Instance, settings: settings);
        await app.ConnectAsync(PresentationTest.Ct);
        Assert.Equal(SupervisorMode.Standalone, app.Client!.Mode);
        Assert.NotNull(app.Shell);

        first.Close(exitCode: null); // канал оборвался — процесс «жив»
        await PresentationTest.UntilAsync(() => app.ConnectionState == ConnectionState.Lost);
        Assert.True(app.ConnectionLost);
        Assert.Equal(("Соединение потеряно", "Переподключиться"), (app.ConnectionTitle, app.ReconnectLabel));
        Assert.Null(app.Shell);
        Assert.Equal(0, probes.Spawns); // супервизор «уже работал» — запускать не пришлось

        probes.Supervisor = second;
        await app.ReconnectAsync();
        Assert.Equal(ConnectionState.Connected, app.ConnectionState);
        Assert.NotNull(app.Shell);
        Assert.Equal((2, 0, 0), (probes.Attaches, probes.Spawns, probes.Children)); // тот же адрес: только подключение
        Assert.False(app.ConnectionLost);
        Assert.Equal(("Не получилось подключиться", "Повторить"), (app.ConnectionTitle, app.ReconnectLabel));
    }

    [Fact]
    public async Task ПередОбновлением_Standalone_ShutdownПоКаналу_ПотомОтключение()
    {
        await using var supervisor = new FakeSupervisor();
        var probes = new Probes { Supervisor = supervisor };
        await using var app = new AppViewModel(probes.Factory(new ClientSettings()), SynchronousDispatcher.Instance);
        await app.ConnectAsync(PresentationTest.Ct);

        await app.DisposeForRestartAsync();
        Assert.Equal(1, supervisor.Count(Methods.SupervisorShutdown));
        Assert.Null(app.Client);
    }

    [Fact]
    public async Task ЗакрытиеОкна_Standalone_ТолькоОтключение_БезShutdown()
    {
        await using var supervisor = new FakeSupervisor();
        var probes = new Probes { Supervisor = supervisor };
        await using var app = new AppViewModel(probes.Factory(new ClientSettings()), SynchronousDispatcher.Instance);
        await app.ConnectAsync(PresentationTest.Ct);

        await app.DisposeAsync();
        Assert.Equal(0, supervisor.Count(Methods.SupervisorShutdown));
    }

    [Fact]
    public void ВкладкаОбщие_ЧипРежимаПишетНастройкуИСохраняет()
    {
        var store = new MemoryClientSettingsStore();
        var tab = new GeneralTabViewModel(store, SynchronousDispatcher.Instance);
        Assert.True(tab.StandaloneSupervisor);
        Assert.Equal("Общие", tab.Title);

        tab.StandaloneSupervisor = false;
        Assert.Equal((SupervisorMode.Child, 1), (store.Settings.SupervisorMode, store.Saves));
        Assert.Contains("потомок", tab.ModeText);

        tab.StandaloneSupervisor = false; // то же значение — без записи
        Assert.Equal(1, store.Saves);
        tab.StandaloneSupervisor = true;
        Assert.Equal((SupervisorMode.Standalone, 2), (store.Settings.SupervisorMode, store.Saves));
    }
}
