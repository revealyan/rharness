using Rharness.Presentation.Updates;

namespace Rharness.Presentation.Tests;

/// <summary>
/// «Обновить» (features 5.5): проверка нашла версию и сразу скачала (прогресс в view-model) → карточка «Пришла обнова X»;
/// «Обновить» без живых сессий освобождает супервизора и перезапускает, с живыми — сначала вопрос с числом («Обновить»/«Отмена»);
/// порядок: сначала супервизор вниз, потом Velopack. Сбой загрузки — .Download.
/// </summary>
public partial class UpdateViewModelTests
{
    /// <summary>Приложение после проверки: 0.1.1 найдена и скачана (10/50/100 %), карточка на месте.</summary>
    private static async Task<(FakeUpdater Updater, UpdateViewModel Vm, MemoryClientSettingsStore Settings)> ReadyAsync(int liveSessions = 0)
    {
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1", "- фикс"), ProgressReports = [10, 50, 100] };
        var settings = new MemoryClientSettingsStore();
        var vm = Vm(updater, liveSessions: liveSessions, settings: settings);
        await vm.CheckCommand.ExecuteAsync();
        Assert.Equal(UpdateState.ReadyToRestart, vm.State);
        return (updater, vm, settings);
    }

    [Fact]
    public async Task Фон_Найдено_СразаСкачиваетСПрогрессом_Готово_КарточкаОбнова()
    {
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1"), ProgressReports = [10, 50, 100] };
        var vm = Vm(updater);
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

        await vm.CheckCommand.ExecuteAsync();

        Assert.Equal([10, 50, 100], progress);
        Assert.Equal([UpdateState.Checking, UpdateState.Available, UpdateState.Downloading, UpdateState.ReadyToRestart], states);
        Assert.Equal((1, 1), (updater.Checks, updater.Downloads));
        Assert.Equal("0.1.1", updater.Downloaded!.Version);
        Assert.True(vm.IsAvailable);
        Assert.Equal("Пришла обнова 0.1.1", vm.CardText);
        Assert.Equal("Версия 0.1.1 скачана — готово к перезапуску.", vm.StatusText);
        Assert.Equal("Обновить", vm.ActionText);
        Assert.True(vm.UpdateCommand.CanExecute);
        Assert.True(vm.RemindLaterCommand.CanExecute);
        Assert.True(vm.SkipVersionCommand.CanExecute);
        Assert.Equal("Пришла обнова 0.1.1", vm.ToastText);
    }

    [Fact]
    public async Task Обновить_БезЖивыхСессий_СтавитФлаг_ОсвобождаетСупервизора_Перезапускает()
    {
        var (updater, vm, settings) = await ReadyAsync();
        var order = new List<string>();
        vm.Restarting += () => order.Add("supervisor");
        updater.Exited += () => order.Add("apply");

        await vm.UpdateCommand.ExecuteAsync();

        Assert.Equal(["supervisor", "apply"], order); // сначала супервизор вниз, потом Velopack
        Assert.Equal(1, updater.Restarts);
        Assert.Equal("0.1.1", settings.Settings.UpdatedToVersion); // после рестарта — тост «Обновлено до 0.1.1»
        Assert.False(vm.ConfirmBeforeRestart);
        Assert.Null(vm.ToastText);
    }

    [Fact]
    public async Task Обновить_ЖивыеСессии_ВопросСЧислом_ОбновитьПерезапускает()
    {
        var (updater, vm, _) = await ReadyAsync(liveSessions: 2);
        Assert.Equal("Пришла обнова 0.1.1", vm.ToastText); // тост висит — вопрос его закрывает

        await vm.UpdateCommand.ExecuteAsync();

        Assert.Equal(UpdateState.ReadyToRestart, vm.State);
        Assert.True(vm.ConfirmBeforeRestart);
        Assert.Equal(2, vm.LiveSessionsAtConfirm);
        Assert.Equal("Живых сессий: 2 — при обновлении они будут закрыты. Обновить?", vm.ConfirmText);
        Assert.Equal(vm.ConfirmText, vm.CardText);
        Assert.True(vm.ConfirmCommand.CanExecute);
        Assert.True(vm.CancelRestartCommand.CanExecute);
        Assert.False(vm.UpdateCommand.CanExecute); // пока не решили — «Обновить» не жмётся
        Assert.False(vm.RemindLaterCommand.CanExecute);
        Assert.Null(vm.ToastText);
        Assert.Equal(0, updater.Restarts);

        await vm.ConfirmCommand.ExecuteAsync();

        Assert.False(vm.ConfirmBeforeRestart);
        Assert.Equal(1, updater.Restarts);
    }

    [Fact]
    public async Task Вопрос_Отмена_ГотовоКПерезапуску_СновоСпрашивает_БезСессийУжеНет()
    {
        var live = 1;
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        var vm = new UpdateViewModel(updater, SynchronousDispatcher.Instance, () => live, new MemoryUpdateCheckStamp(), new MemoryClientSettingsStore());
        await vm.CheckCommand.ExecuteAsync();

        await vm.UpdateCommand.ExecuteAsync();
        Assert.True(vm.ConfirmBeforeRestart);
        await vm.CancelRestartCommand.ExecuteAsync();
        Assert.False(vm.ConfirmBeforeRestart);
        Assert.Equal((UpdateState.ReadyToRestart, 0), (vm.State, updater.Restarts));
        Assert.Equal("Обновить", vm.ActionText);

        await vm.UpdateCommand.ExecuteAsync(); // сессии всё ещё живы — снова спрашиваем
        Assert.True(vm.ConfirmBeforeRestart);
        live = 0;
        await vm.CancelRestartCommand.ExecuteAsync();
        await vm.UpdateCommand.ExecuteAsync(); // сессий нет — без вопроса
        Assert.False(vm.ConfirmBeforeRestart);
        Assert.Equal(1, updater.Restarts);
        Assert.Equal(1, updater.Downloads); // повторно не качали
    }

}
