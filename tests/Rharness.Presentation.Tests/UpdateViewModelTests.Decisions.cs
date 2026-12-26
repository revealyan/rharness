using Rharness.Presentation.Updates;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Решения человека (features 5.5): «Напомнить позже» — карточка уходит на сутки (хранится в настройках, переживает
/// перезапуск); «Пропустить эту версию» — до следующей версии.
/// </summary>
public partial class UpdateViewModelTests
{
    private static UpdateViewModel VmAt(Clock clock, FakeUpdater updater, MemoryClientSettingsStore settings) =>
        Vm(updater, settings: settings, utcNow: clock.UtcNow);

    [Fact]
    public async Task НапомнитьПозже_КарточкаУходит_ЧерезДеньВозвращается_БезСкачиванияЗаново()
    {
        var clock = new Clock();
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        var settings = new MemoryClientSettingsStore();
        var vm = VmAt(clock, updater, settings);
        await vm.CheckCommand.ExecuteAsync();
        Assert.True(vm.IsAvailable);

        await vm.RemindLaterCommand.ExecuteAsync();

        Assert.False(vm.IsAvailable); // карточка ушла
        Assert.Null(vm.ToastText);
        Assert.Equal(clock.Now.AddHours(24), settings.Settings.RemindAfterUtc);
        Assert.Equal(UpdateState.ReadyToRestart, vm.State); // пакет скачан
        Assert.True(vm.HasUpdate); // вкладке «О программе» кнопка «Обновить» всё ещё нужна
        Assert.True(vm.UpdateCommand.CanExecute);
        Assert.False(vm.RemindLaterCommand.CanExecute);
        Assert.Equal("Версия 0.1.1 скачана — напомним через день.", vm.StatusText);

        await vm.CheckAutoAsync(); // через 4 часа — карточки всё ещё нет
        clock.Now = clock.Now.AddHours(4);
        await vm.CheckAutoAsync();
        Assert.False(vm.IsAvailable);

        clock.Now = clock.Now.AddHours(20); // сутки прошли
        await vm.CheckAutoAsync();

        Assert.True(vm.IsAvailable); // карточка вернулась
        Assert.Null(settings.Settings.RemindAfterUtc);
        Assert.Equal(1, updater.Downloads); // повторно не качали
        Assert.Equal(UpdateState.ReadyToRestart, vm.State);
    }

    [Fact]
    public async Task НапомнитьПозже_ПереживаетПерезапуск_НовыйЭкземплярКарточкуПрячет()
    {
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        var settings = new MemoryClientSettingsStore();
        var first = Vm(updater, settings: settings);
        await first.CheckCommand.ExecuteAsync();
        await first.RemindLaterCommand.ExecuteAsync();

        var second = Vm(new FakeUpdater { CurrentVersion = "0.1.0", PendingUpdate = new AvailableUpdate("0.1.1") }, settings: settings);

        Assert.Equal(UpdateState.ReadyToRestart, second.State);
        Assert.False(second.IsAvailable); // отложенное в прошлом запуске — снова скрыто
        Assert.Equal(1, settings.Saves);
    }

    [Fact]
    public async Task ПропуститьВерсию_НеПоказывается_ПокаНеВыйдетДругая()
    {
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        var settings = new MemoryClientSettingsStore();
        var vm = Vm(updater, settings: settings);
        await vm.CheckCommand.ExecuteAsync();

        await vm.SkipVersionCommand.ExecuteAsync();

        Assert.Equal(UpdateState.UpToDate, vm.State);
        Assert.False(vm.IsAvailable);
        Assert.False(vm.HasUpdate);
        Assert.Equal("0.1.1", settings.Settings.SkippedVersion);
        Assert.Equal("У вас последняя версия. Версия 0.1.1 пропущена — до следующей.", vm.StatusText);

        await vm.CheckCommand.ExecuteAsync(); // та же версия — не качаем и не показываем
        Assert.Equal(UpdateState.UpToDate, vm.State);
        Assert.False(vm.IsAvailable);
        Assert.Equal(1, updater.Downloads);

        updater.Next = new AvailableUpdate("0.1.2"); // вышла другая
        await vm.CheckCommand.ExecuteAsync();
        Assert.Equal(UpdateState.ReadyToRestart, vm.State);
        Assert.True(vm.IsAvailable);
        Assert.Equal("Пришла обнова 0.1.2", vm.CardText);
        Assert.Equal(2, updater.Downloads);
    }

    [Fact]
    public async Task ПропуститьВерсию_СразуПослеПроверки_НоДоЗагрузки_ТожеРаботает()
    {
        // состояние Available транзитное (качаем сразу) — пропустить можно и по готовой карточке, и по «не получилось»
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1"), DownloadError = new IOException("сеть") };
        var settings = new MemoryClientSettingsStore();
        var vm = Vm(updater, settings: settings);
        await vm.CheckCommand.ExecuteAsync();
        Assert.Equal(UpdateState.DownloadFailed, vm.State);

        await vm.SkipVersionCommand.ExecuteAsync();

        Assert.False(vm.IsAvailable);
        Assert.Equal("0.1.1", settings.Settings.SkippedVersion);
    }
}
