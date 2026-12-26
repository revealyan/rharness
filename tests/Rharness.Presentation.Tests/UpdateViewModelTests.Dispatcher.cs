using Rharness.Presentation.Updates;

namespace Rharness.Presentation.Tests;

/// <summary>Все изменения view-model — только через диспетчер UI (очередь): до её выполнения ничего не меняется.</summary>
public partial class UpdateViewModelTests
{
    [Fact]
    public async Task Изменения_ТолькоЧерезДиспетчер_ДоВыполненияОчередиНичегоНеМеняется()
    {
        var dispatcher = new QueuedDispatcher();
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        var vm = Vm(updater, dispatcher: dispatcher);

        var run = vm.CheckCommand.ExecuteAsync();
        while (dispatcher.Pending == 0)
        {
            await Task.Delay(1, PresentationTest.Ct); // проверка идёт в пуле; первое, что она постит — «проверяем»
        }

        Assert.Equal(UpdateState.NotChecked, vm.State);
        while (!run.IsCompleted)
        {
            dispatcher.Drain(); // решение «качать» принимает UI-поток — без очереди проверка не идёт дальше
            await Task.Delay(1, PresentationTest.Ct);
        }

        await run;
        dispatcher.Drain(); // последний пост (ReadyToRestart) мог встать в очередь уже после завершения команды
        Assert.Equal(UpdateState.ReadyToRestart, vm.State);
    }
}
