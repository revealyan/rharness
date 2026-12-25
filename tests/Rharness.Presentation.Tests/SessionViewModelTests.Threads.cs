using Rharness.Presentation;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Баг-лист 1 (потоки): после await карточка апрува и команды меняются только через IUiDispatcher.</summary>
public partial class SessionViewModelTests
{
    [Fact]
    public async Task ОтветНаАпрув_УходитВКаналСразу_КарточкаЗакрываетсяТолькоЧерезДиспетчер()
    {
        var dispatcher = new QueuedDispatcher();
        await using var supervisor = Supervisor();
        await using var app = new AppViewModel(new FakeSupervisorFactory(supervisor), dispatcher);
        await app.ConnectAsync(PresentationTest.Ct);
        dispatcher.Drain();
        var session = PresentationTest.Draft(app.Shell!);
        session.Composer.Text = "Привет";
        await session.SendCommand.ExecuteAsync();
        dispatcher.Drain();
        Assert.Equal("s_1", session.SessionId);

        supervisor.Event("s_1", 2, "approval",
            """{"approvalId":"a_01","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","status":"pending"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        dispatcher.Drain();
        var approval = Assert.Single(session.Transcript.OfType<ApprovalItem>());
        Assert.True(approval.AllowCommand.CanExecute);

        await approval.AllowCommand.ExecuteAsync();
        Assert.Equal(1, supervisor.Count(Methods.ApprovalRespond)); // ответ уже в канале
        Assert.False(approval.IsAnswered); // а карточка ждёт своей очереди в UI-потоке
        Assert.True(approval.AllowCommand.IsRunning);

        dispatcher.Drain();
        Assert.True(approval.IsAnswered);
        Assert.Equal("Ответ отправлен", approval.OutcomeText);
        Assert.False(approval.AllowCommand.CanExecute); // не ответить дважды
        Assert.False(approval.AllowCommand.IsRunning);
    }
}
