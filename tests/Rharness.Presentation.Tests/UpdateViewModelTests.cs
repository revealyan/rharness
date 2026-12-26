using Rharness.Presentation.Updates;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Обновление приложения (features 5.5): проверка — актуально / нашла версию и сразу скачала / ошибка текстом; автопроверка
/// при старте и каждые 4 часа (метка, выключается чекбоксом); не установленная копия обновляться не может.
/// Решения человека и тост — .Decisions и .Toast; «Обновить» и перезапуск — .Restart и .Download; диспетчер — .Dispatcher.
/// На фейковом <see cref="IUpdater"/>.
/// </summary>
public partial class UpdateViewModelTests
{
    /// <summary>Часы для view-model: тест двигает время, когда хочет (передаётся <see cref="UtcNow"/>).</summary>
    private sealed class Clock
    {
        public DateTime Now { get; set; } = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

        public DateTime UtcNow() => Now;
    }

    private static UpdateViewModel Vm(FakeUpdater updater, MemoryUpdateCheckStamp? stamp = null, int liveSessions = 0, IUiDispatcher? dispatcher = null,
        MemoryClientSettingsStore? settings = null, Func<DateTime>? utcNow = null, Func<TimeSpan, Task>? delay = null) =>
        new(updater, dispatcher ?? SynchronousDispatcher.Instance, () => liveSessions, stamp ?? new MemoryUpdateCheckStamp(), settings ?? new MemoryClientSettingsStore(),
            utcNow ?? (() => new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc)), delay ?? (_ => new TaskCompletionSource().Task));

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
        Assert.Equal(0, updater.Downloads);
    }

    [Fact]
    public async Task ОшибкаПроверки_Текстом_МеткаНеСтавится_КарточкиНет_КнопкаМожноЕщёРаз()
    {
        var stamp = new MemoryUpdateCheckStamp();
        var updater = new FakeUpdater { CheckError = new HttpRequestException("нет сети") };
        var vm = Vm(updater, stamp);

        await vm.CheckCommand.ExecuteAsync();

        Assert.Equal(UpdateState.Failed, vm.State);
        Assert.Equal("нет сети", vm.Error);
        Assert.False(vm.IsAvailable); // фон: сетевая ошибка никого не дёргает
        Assert.Null(stamp.LastCheckUtc);
        Assert.True(vm.CheckCommand.CanExecute); // повторить можно

        updater.CheckError = null;
        await vm.CheckCommand.ExecuteAsync();
        Assert.Equal(UpdateState.UpToDate, vm.State);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task АвтоПроверка_НеЧащеРазаВЧетыреЧаса_УспехСтавитМетку()
    {
        var stamp = new MemoryUpdateCheckStamp();
        var updater = new FakeUpdater { Next = null };
        var clock = new Clock();
        var vm = Vm(updater, stamp, utcNow: clock.UtcNow);

        await vm.CheckAutoAsync();
        Assert.Equal(UpdateState.UpToDate, vm.State);
        Assert.Equal(1, updater.Checks);

        await vm.CheckAutoAsync(); // 4 часа не прошло — не проверяем
        Assert.Equal(1, updater.Checks);

        clock.Now = clock.Now.AddHours(4);
        await vm.CheckAutoAsync();
        Assert.Equal(2, updater.Checks);
    }

    [Fact]
    public async Task АвтоПроверка_Выключена_НеПроверяет_РучнаяРаботает()
    {
        var updater = new FakeUpdater { Next = null };
        var settings = new MemoryClientSettingsStore(new ClientSettings { AutoCheckUpdates = false });
        var vm = Vm(updater, settings: settings);

        Assert.False(vm.AutoCheckEnabled);
        await vm.CheckAutoAsync();
        Assert.Equal(0, updater.Checks);

        await vm.CheckCommand.ExecuteAsync(); // кнопка работает и при выключенной автопроверке
        Assert.Equal(1, updater.Checks);

        vm.AutoCheckEnabled = true;
        Assert.True(settings.Settings.AutoCheckUpdates);
        Assert.Equal(1, settings.Saves);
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
    public async Task СкачанноеРанее_СразаГотовоКПерезапуску_ПроверкаНеТеряет_НеКачаетПовторно()
    {
        var updater = new FakeUpdater { PendingUpdate = new AvailableUpdate("0.1.1"), Next = new AvailableUpdate("0.1.1") };
        var vm = Vm(updater);

        Assert.Equal(UpdateState.ReadyToRestart, vm.State);
        Assert.Equal("Версия 0.1.1 скачана — готово к перезапуску.", vm.StatusText);
        Assert.Equal("Обновить", vm.ActionText);
        Assert.True(vm.IsAvailable);
        Assert.Null(vm.ToastText); // тост «пришла обнова» — только в момент загрузки

        await vm.CheckCommand.ExecuteAsync();
        Assert.Equal(UpdateState.ReadyToRestart, vm.State);
        Assert.Equal(0, updater.Downloads);
    }
}
