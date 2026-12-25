using Rharness.Presentation.Updates;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Обновление приложения (features 11.2): проверка — актуально / доступна версия X / ошибка текстом; автопроверка при
/// старте не чаще раза в день (метка); не установленная копия обновляться не может. На фейковом <see cref="IUpdater"/>.
/// </summary>
public partial class UpdateViewModelTests
{
    private static UpdateViewModel Vm(FakeUpdater updater, MemoryUpdateCheckStamp? stamp = null, bool liveSessions = false, IUiDispatcher? dispatcher = null) =>
        new(updater, dispatcher ?? SynchronousDispatcher.Instance, () => liveSessions, stamp ?? new MemoryUpdateCheckStamp());

    [Fact]
    public void Не_Установлено_ВерсияСборки_КомандыНедоступны_СтатусПоясняет()
    {
        var vm = Vm(new FakeUpdater { IsInstalled = false, CurrentVersion = "0.1.0" });

        Assert.Equal(UpdateState.NotChecked, vm.State);
        Assert.False(vm.CheckCommand.CanExecute);
        Assert.False(vm.UpdateCommand.CanExecute);
        Assert.False(vm.IsAvailable);
        Assert.Equal("Запущено не из установленной копии — обновления недоступны.", vm.StatusText);
    }

    [Fact]
    public async Task Проверка_Актуально_МеткаПоставлена_КарточкиНет()
    {
        var stamp = new MemoryUpdateCheckStamp();
        var updater = new FakeUpdater { Next = null };
        var vm = Vm(updater, stamp);

        await vm.CheckCommand.ExecuteAsync();

        Assert.Equal(UpdateState.UpToDate, vm.State);
        Assert.Equal("У вас последняя версия.", vm.StatusText);
        Assert.False(vm.IsAvailable);
        Assert.False(vm.UpdateCommand.CanExecute);
        Assert.NotNull(stamp.LastCheckUtc);
        Assert.Equal(1, updater.Checks);
    }

    [Fact]
    public async Task Проверка_ЕстьВерсия_КарточкаДоступна_КнопкаОбновить()
    {
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1", "- фикс") };
        var vm = Vm(updater);

        await vm.CheckCommand.ExecuteAsync();

        Assert.Equal(UpdateState.Available, vm.State);
        Assert.Equal("Доступна версия 0.1.1.", vm.StatusText);
        Assert.Equal("Обновить", vm.ActionText);
        Assert.True(vm.IsAvailable);
        Assert.True(vm.UpdateCommand.CanExecute);
        Assert.Equal("0.1.1", vm.Update!.Version);
    }

    [Fact]
    public async Task ОшибкаПроверки_Текстом_МеткаНеСтавится_КнопкаМожноЕщёРаз()
    {
        var stamp = new MemoryUpdateCheckStamp();
        var updater = new FakeUpdater { CheckError = new HttpRequestException("нет сети") };
        var vm = Vm(updater, stamp);

        await vm.CheckCommand.ExecuteAsync();

        Assert.Equal(UpdateState.Failed, vm.State);
        Assert.Equal("нет сети", vm.Error);
        Assert.False(vm.IsAvailable);
        Assert.Null(stamp.LastCheckUtc);
        Assert.True(vm.CheckCommand.CanExecute); // повторить можно

        updater.CheckError = null;
        await vm.CheckCommand.ExecuteAsync();
        Assert.Equal(UpdateState.UpToDate, vm.State);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task АвтоПроверка_НеЧащеРазаВДень_УспехСтавитМетку()
    {
        var stamp = new MemoryUpdateCheckStamp();
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        var vm = Vm(updater, stamp);

        await vm.CheckAutoAsync();
        Assert.Equal(UpdateState.Available, vm.State);
        Assert.Equal(1, updater.Checks);

        await vm.CheckAutoAsync(); // метка свежая — не проверяем
        Assert.Equal(1, updater.Checks);

        stamp.Save(DateTime.UtcNow.AddHours(-25));
        await vm.CheckAutoAsync();
        Assert.Equal(2, updater.Checks);
    }

    [Fact]
    public async Task АвтоПроверка_НеУстановлено_НичегоНеДелает()
    {
        var updater = new FakeUpdater { IsInstalled = false };
        await Vm(updater).CheckAutoAsync();
        Assert.Equal(0, updater.Checks);
        Assert.Equal(UpdateState.NotChecked, Vm(updater).State);
    }

    [Fact]
    public async Task СкачанноеРанее_СразаГотовоКПерезапуску_ПроверкаНеТеряет()
    {
        var updater = new FakeUpdater { PendingUpdate = new AvailableUpdate("0.1.1"), Next = new AvailableUpdate("0.1.1") };
        var vm = Vm(updater);

        Assert.Equal(UpdateState.ReadyToRestart, vm.State);
        Assert.Equal("Версия 0.1.1 скачана — готово к перезапуску.", vm.StatusText);
        Assert.Equal("Обновить и перезапустить", vm.ActionText);
        Assert.True(vm.IsAvailable);

        await vm.CheckCommand.ExecuteAsync();
        Assert.Equal(UpdateState.ReadyToRestart, vm.State);
    }

    [Fact]
    public async Task Изменения_ТолькоЧерезДиспетчер_ДоВыполненияОчередиНичегоНеМеняется()
    {
        var dispatcher = new QueuedDispatcher();
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        var vm = Vm(updater, dispatcher: dispatcher);

        await vm.CheckCommand.ExecuteAsync();

        Assert.True(dispatcher.Pending > 0);
        Assert.Equal(UpdateState.NotChecked, vm.State);
        dispatcher.Drain();
        Assert.Equal(UpdateState.Available, vm.State);
    }
}
