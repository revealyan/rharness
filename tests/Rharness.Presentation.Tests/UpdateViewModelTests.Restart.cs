using System.ComponentModel;
using Rharness.Presentation.Updates;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Обновление (features 11.2, 11.3): «Обновить» качает с прогрессом и перезапускает; при живых сессиях — предупреждение
/// «живые сессии умрут», «Продолжить»/«Позже»; ошибка загрузки текстом, можно повторить.
/// </summary>
public partial class UpdateViewModelTests
{
    /// <summary>Приложение с доступной версией 0.1.1 после проверки; загрузка сообщает 10/50/100 %.</summary>
    private static async Task<(FakeUpdater Updater, UpdateViewModel Vm)> AvailableAsync(bool liveSessions = false)
    {
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1"), ProgressReports = [10, 50, 100] };
        var vm = Vm(updater, liveSessions: liveSessions);
        await vm.CheckCommand.ExecuteAsync();
        Assert.Equal(UpdateState.Available, vm.State);
        return (updater, vm);
    }

    [Fact]
    public async Task Обновить_СкачиваетСПрогрессом_ИПерезапускаетБезЖивыхСессий()
    {
        var (updater, vm) = await AvailableAsync();
        var progress = new List<int>();
        var states = new List<UpdateState>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.Progress))
            {
                progress.Add(vm.Progress);
            }

            if (e.PropertyName == nameof(vm.State))
            {
                states.Add(vm.State);
            }
        };
        var restarting = 0;
        vm.Restarting += () => restarting++;

        await vm.UpdateCommand.ExecuteAsync();

        Assert.Equal([10, 50, 100], progress);
        Assert.Equal([UpdateState.Downloading, UpdateState.ReadyToRestart], states);
        Assert.Equal((1, 1, 1), (updater.Downloads, updater.Restarts, restarting));
        Assert.Equal("0.1.1", updater.Downloaded!.Version);
        Assert.Equal(UpdateState.ReadyToRestart, vm.State); // в реальном запуске процесс уже завершён (Velopack)
    }

    [Fact]
    public async Task Обновить_ЖивыеСессии_Предупреждение_ПродолжитьПерезапускает()
    {
        var (updater, vm) = await AvailableAsync(liveSessions: true);

        await vm.UpdateCommand.ExecuteAsync();

        Assert.Equal(UpdateState.ReadyToRestart, vm.State);
        Assert.True(vm.ConfirmBeforeRestart);
        Assert.True(vm.ConfirmCommand.CanExecute);
        Assert.True(vm.CancelRestartCommand.CanExecute);
        Assert.False(vm.UpdateCommand.CanExecute); // пока не решили — «Обновить» не жмётся
        Assert.True(vm.IsAvailable);
        Assert.Equal(0, updater.Restarts);

        await vm.ConfirmCommand.ExecuteAsync();

        Assert.False(vm.ConfirmBeforeRestart);
        Assert.Equal(1, updater.Restarts);
    }

    [Fact]
    public async Task Предупреждение_Позже_ГотовоКПерезапуску_ОбновитьСноваСпрашивает_БезСессийУжеНет()
    {
        var live = true;
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        var vm = new UpdateViewModel(updater, SynchronousDispatcher.Instance, () => live, new MemoryUpdateCheckStamp());
        await vm.CheckCommand.ExecuteAsync();

        await vm.UpdateCommand.ExecuteAsync();
        Assert.True(vm.ConfirmBeforeRestart);
        await vm.CancelRestartCommand.ExecuteAsync();
        Assert.False(vm.ConfirmBeforeRestart);
        Assert.Equal((UpdateState.ReadyToRestart, 0), (vm.State, updater.Restarts));
        Assert.Equal("Обновить и перезапустить", vm.ActionText);

        await vm.UpdateCommand.ExecuteAsync(); // сессии всё ещё живы — снова спрашиваем
        Assert.True(vm.ConfirmBeforeRestart);
        live = false;
        await vm.CancelRestartCommand.ExecuteAsync();
        await vm.UpdateCommand.ExecuteAsync(); // сессий нет — без вопроса
        Assert.False(vm.ConfirmBeforeRestart);
        Assert.Equal(1, updater.Restarts);
        Assert.Equal(1, updater.Downloads); // повторно не качали
    }

    [Fact]
    public async Task ОшибкаЗагрузки_Текстом_МожноПовторить()
    {
        var (updater, vm) = await AvailableAsync();
        updater.DownloadError = new IOException("диск переполнен");

        await vm.UpdateCommand.ExecuteAsync();

        Assert.Equal((UpdateState.Failed, "диск переполнен", 0), (vm.State, vm.Error, updater.Restarts));
        Assert.False(vm.IsAvailable);
        Assert.True(vm.UpdateCommand.CanExecute); // версия осталась доступной — повторить
        updater.DownloadError = null;
        await vm.UpdateCommand.ExecuteAsync();
        Assert.Equal(1, updater.Restarts);
        Assert.Equal(2, updater.Downloads);
    }

    [Fact]
    public async Task Приложение_ЖивыеСессии_ИзСпискаСупервизора()
    {
        const string list =
            """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"a","projectPath":"C:\\work\\app","state":"idle","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","lastEventAt":"2026-12-21T14:00:00.000Z"}]}""";
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.SessionList, list));
        await using var app = new AppViewModel(new FakeSupervisorFactory(supervisor), SynchronousDispatcher.Instance, updater);
        await app.ConnectAsync(PresentationTest.Ct);

        Assert.Equal(("0.1.0", true), (app.Update.CurrentVersion, app.Update.IsInstalled)); // updater из конструктора
        Assert.True(app.Shell!.HasLiveSessions); // сессия из session/list

        await app.Update.CheckCommand.ExecuteAsync();
        await app.Update.UpdateCommand.ExecuteAsync();
        Assert.True(app.Update.ConfirmBeforeRestart); // живая сессия — предупреждение
        Assert.Equal(0, updater.Restarts);
    }

    [Fact]
    public async Task PropertyChanged_НаВсеВычисляемыеСвойства()
    {
        var vm = Vm(new FakeUpdater { Next = new AvailableUpdate("0.1.1") });
        var changed = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await vm.CheckCommand.ExecuteAsync();

        Assert.Contains(nameof(vm.State), changed);
        Assert.Contains(nameof(vm.StatusText), changed);
        Assert.Contains(nameof(vm.ActionText), changed);
        Assert.Contains(nameof(vm.IsAvailable), changed);
        Assert.Contains(nameof(vm.IsBusy), changed);
    }
}
