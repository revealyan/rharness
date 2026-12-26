using Rharness.Presentation.Updates;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Тост обновления (features 5.5): «Обновлено до X» после рестарта — один раз и только если версия совпала;
/// «Пришла обнова X» — с кнопкой «Обновить», закрывается крестиком, гаснет сам через 8 секунд.
/// </summary>
public partial class UpdateViewModelTests
{
    [Fact]
    public async Task Тост_ОбновленоДо_ПослеРестарта_ОдинРаз_ФлагСтерт()
    {
        var settings = new MemoryClientSettingsStore(new ClientSettings { UpdatedToVersion = "0.1.1" });

        var vm = Vm(new FakeUpdater { CurrentVersion = "0.1.1" }, settings: settings);

        Assert.Equal("Обновлено до 0.1.1", vm.ToastText);
        Assert.True(vm.IsToastVisible);
        Assert.Null(vm.ToastActionText); // без кнопки
        Assert.Null(settings.Settings.UpdatedToVersion);
        Assert.Equal(1, settings.Saves);

        Assert.True(vm.DismissToastCommand.CanExecute);
        await vm.DismissToastCommand.ExecuteAsync();
        Assert.Null(vm.ToastText);
        Assert.False(vm.IsToastVisible);

        Assert.Null(Vm(new FakeUpdater { CurrentVersion = "0.1.1" }, settings: settings).ToastText); // второй раз — нет
    }

    [Fact]
    public void Тост_ОбновленоДо_НеПоказывается_ЕслиОбновлениеНеПрименилось_ФлагСтерт()
    {
        var settings = new MemoryClientSettingsStore(new ClientSettings { UpdatedToVersion = "0.1.1" });

        var vm = Vm(new FakeUpdater { CurrentVersion = "0.1.0" }, settings: settings);

        Assert.Null(vm.ToastText);
        Assert.Null(settings.Settings.UpdatedToVersion);
    }

    [Fact]
    public async Task Тост_ПришлаОбнова_КнопкаОбновить_ЗакрываетсяКрестиком_ИСамЧерезВосемьСекунд()
    {
        var delays = new List<TimeSpan>();
        var hide = new TaskCompletionSource();
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        var vm = Vm(updater, delay: span =>
        {
            delays.Add(span);
            return hide.Task;
        });
        await vm.CheckCommand.ExecuteAsync();

        Assert.Equal("Пришла обнова 0.1.1", vm.ToastText);
        Assert.Equal("Обновить", vm.ToastActionText);
        Assert.Same(vm.UpdateCommand, vm.ToastAction);
        Assert.Equal([TimeSpan.FromSeconds(8)], delays);

        await vm.DismissToastCommand.ExecuteAsync();
        Assert.Null(vm.ToastText);
        Assert.False(vm.DismissToastCommand.CanExecute);

        await vm.SkipVersionCommand.ExecuteAsync(); // ничего не сломалось после закрытия тоста
        Assert.Equal(UpdateState.UpToDate, vm.State);

        hide.SetResult(); // таймер «напомнить позже» тоста уже закрытого — не трогает состояние
        await Task.Yield();
        Assert.Null(vm.ToastText);
    }

    [Fact]
    public async Task Тост_ГаснетСам_КогдаВышлоВремя()
    {
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        var vm = Vm(updater, delay: _ => Task.CompletedTask); // время тоста истекло сразу
        await vm.CheckCommand.ExecuteAsync();
        await Task.Yield(); // продолжение после задержки — в пуле, пост в UI — синхронный
        await Task.Yield();

        Assert.Null(vm.ToastText); // погас сам
        Assert.True(vm.IsAvailable); // карточка осталась
    }
}
