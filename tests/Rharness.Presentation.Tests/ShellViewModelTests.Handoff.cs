using Rharness.Presentation.Notifications;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// R0.4b: «Перенести в новую сессию» (features 7.3) и кнопка «Импорт» (2.5) на уровне оболочки. <c>session/handoff</c> из меню строки
/// и из меню «⋯» шапки → список перечитан, новая сессия (дочка старой) открыта; SESSION_BUSY — тост «прервите ход».
/// Импорт: <c>foreign/import</c> → список перечитан → импортированная открыта; truncated → тост о последних 2 000 записях.
/// </summary>
public partial class ShellViewModelTests
{
    private const string OldList =
        """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"idle","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","title":"Старая"}]}""";

    private const string NewList =
        """{"sessions":[{"sessionId":"s_9","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"idle","waitingForApproval":false,"createdAt":"2026-12-28T13:00:00.000Z","title":"→ Старая","parentId":"s_1"},{"sessionId":"s_1","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"exited","waitingForApproval":false,"createdAt":"2026-12-21T13:00:00.000Z","title":"Старая","endReason":"closed"}]}""";

    [Fact]
    public async Task Перенос_ИзМенюСтроки_HandoffAsync_СписокПеречитан_НоваяОткрыта()
    {
        var handed = false;
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SessionList, request => FakeSupervisor.Ok(request, handed ? NewList : OldList));
            s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
            s.On(Methods.SessionHandoff, request =>
            {
                handed = true; // после переноса список другой: новая сессия + закрытая старая
                return FakeSupervisor.Ok(request, """{"sessionId":"s_9","model":"sonnet","cwd":"C:\\work\\app","permissionMode":"default","capabilities":[]}""");
            });
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var toasts = new List<string>();
        shell.Notification += toasts.Add;
        var row = Row(shell, "s_1");
        Assert.True(shell.HandoffCommand.CanExecute(row));

        shell.HandoffCommand.Execute(row);
        await PresentationTest.UntilAsync(() => shell.ActiveSession?.SessionId == "s_9");
        var call = PresentationTest.Params(supervisor.Request(Methods.SessionHandoff), ProtocolJson.Wire.SessionHandoffParams);
        Assert.Equal(("s_1", null), (call.SessionId, call.TargetHarness));
        Assert.Equal("→ Старая", Row(shell, "s_9").Title);
        Assert.Equal("s_1", Row(shell, "s_9").ParentId); // дочка старой — дерево сайдбара
        Assert.False(shell.IsHandoffRunning);
        Assert.Empty(toasts);
    }

    [Fact]
    public async Task Перенос_ИзМенюШапки_КомандаСессии_ИSESSION_BUSYТост()
    {
        var busy = true;
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SessionList, OldList);
            s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
            s.On(Methods.AccountsList, """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid"}]}""");
            s.On(Methods.SessionHistory, """{"events":[],"nextAfterSeq":null}""");
            s.On(Methods.SessionHandoff, request => busy
                ? FakeSupervisor.Fail(request, (int)RpcErrorCode.SessionBusy, "turn in progress")
                : FakeSupervisor.Ok(request, """{"sessionId":"s_9","model":"sonnet","cwd":"C:\\work\\app","permissionMode":"default","capabilities":[]}"""));
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var toasts = new List<string>();
        shell.Notification += toasts.Add;
        var session = shell.Open(Row(shell, "s_1"));
        Assert.True(session.HandoffCommand.CanExecute);

        await session.HandoffCommand.ExecuteAsync(); // меню «⋯» шапки → Shell.HandoffAsync
        await PresentationTest.UntilAsync(() => toasts.Count == 1);
        Assert.Equal("Ход ещё идёт — прервите его и перенесите снова.", toasts[0]);
        Assert.Same(session, shell.ActiveSession); // старая остаётся открытой

        busy = false;
        await session.HandoffCommand.ExecuteAsync();
        await PresentationTest.UntilAsync(() => supervisor.Count(Methods.SessionHandoff) == 2);
        Assert.Single(toasts); // успех — без нового тоста
    }

    [Fact]
    public async Task Импорт_ОткрытиеДиалога_Импорт_СписокПеречитан_Открыта_TruncatedТост()
    {
        var imported = false;
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SessionList, request => FakeSupervisor.Ok(request, imported ? """{"sessions":[{"sessionId":"s_imp","harness":"claude","accountId":"","projectPath":"C:\\work\\app","state":"exited","waitingForApproval":false,"createdAt":"2026-12-20T10:00:00.000Z","title":"Рефакторинг","source":"imported"}]}""" : """{"sessions":[]}"""));
            s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
            s.On(Methods.ForeignList, """{"sessions":[{"nativeId":"n-1","projectPath":"C:\\work\\app","title":"Рефакторинг","startedAt":"2026-12-27T10:00:00Z","lastAt":"2026-12-27T11:30:00Z","messageCount":9000,"isSidechain":false,"sizeBytes":83886080}],"importedCount":0}""");
            s.On(Methods.ForeignImport, request =>
            {
                imported = true;
                return FakeSupervisor.Ok(request, """{"sessionId":"s_imp","eventCount":2000,"skippedLines":12,"truncated":true}""");
            });
            s.On(Methods.SessionHistory, """{"events":[],"nextAfterSeq":null}""");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var toasts = new List<string>();
        shell.Notification += toasts.Add;
        Assert.Equal("claude", shell.Import.Harness); // первый установленный харнес

        await shell.OpenImportCommand.ExecuteAsync();
        Assert.True(shell.Import.IsOpen);
        Assert.True(shell.Import.ImportCommand.CanExecute);
        await shell.Import.ImportCommand.ExecuteAsync();

        await PresentationTest.UntilAsync(() => shell.ActiveSession?.SessionId == "s_imp");
        Assert.Equal(("Рефакторинг", SessionState.Exited), (shell.ActiveSession!.Title, shell.ActiveSession.State));
        Assert.Equal([ToastTexts.ImportTruncated], toasts); // большая — только последние 2 000 записей
        Assert.False(shell.Import.IsOpen);
    }
}
