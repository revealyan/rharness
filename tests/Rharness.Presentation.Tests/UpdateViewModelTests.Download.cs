using System.ComponentModel;
using Rharness.Presentation.Updates;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Загрузка и карточка (features 5.5): сбой загрузки — карточка «не получилось — повторить»; число живых сессий — из
/// списка супервизора; PropertyChanged по всем вычисляемым свойствам.
/// </summary>
public partial class UpdateViewModelTests
{
    [Fact]
    public async Task ОшибкаЗагрузки_КарточкаНеПолучилось_МожноПовторить()
    {
        var updater = new FakeUpdater { Next = new AvailableUpdate("0.1.1") };
        var vm = Vm(updater);
        updater.DownloadError = new IOException("диск переполнен");

        await vm.CheckCommand.ExecuteAsync();

        Assert.Equal((UpdateState.DownloadFailed, "диск переполнен"), (vm.State, vm.Error));
        Assert.True(vm.IsAvailable); // карточка «не получилось — повторить»
        Assert.Equal("Не получилось скачать 0.1.1", vm.CardText);
        Assert.Equal("Повторить", vm.ActionText);
        Assert.Null(vm.ToastText);
        Assert.Equal(0, updater.Restarts);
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
        Assert.Equal(1, app.Shell!.LiveSessionCount); // сессия из session/list

        await app.Update.CheckCommand.ExecuteAsync();
        await app.Update.UpdateCommand.ExecuteAsync();
        Assert.True(app.Update.ConfirmBeforeRestart); // живая сессия — вопрос
        Assert.Equal("Живых сессий: 1 — при обновлении они будут закрыты. Обновить?", app.Update.ConfirmText);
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
        Assert.Contains(nameof(vm.ToastText), changed);
    }
}
