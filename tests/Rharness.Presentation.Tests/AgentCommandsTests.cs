using System.Text.Json.Serialization.Metadata;
using Rharness.Presentation;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Меню команд сессии «⋯» (R0.6b): свои команды + slash-команды из session/commands, /cost → session/command, SESSION_BUSY — заметкой,
/// compactBoundary — строка «Контекст сжат» в транскрипте; «Сжать» в панели «Контекст».</summary>
public class AgentCommandsTests
{
    private const string Commands =
        """{"commands":[{"id":"interrupt","title":"Прервать","kind":"method"},{"id":"compact","title":"Сжать контекст","kind":"slash","args":"instructions"},{"id":"context","title":"Контекст","kind":"slash"},{"id":"cost","title":"Стоимость","kind":"slash"},{"id":"model","title":"Модель","kind":"slash","args":"model"}]}""";

    private static FakeSupervisor Supervisor(Action<FakeSupervisor>? extra = null) => new(s =>
    {
        s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        s.On(Methods.AccountsList, """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid"}]}""");
        s.On(Methods.SessionStart, """{"sessionId":"s_1","model":"claude-sonnet-4-5","cwd":"C:\\work\\app","permissionMode":"acceptEdits","capabilities":["interrupt","slashCommands"]}""");
        s.On(Methods.SessionCommands, Commands);
        s.On(Methods.SessionCommand, "{}");
        extra?.Invoke(s);
    });

    [Fact]
    public async Task Меню_СвоиКомандыПлюсSlash_ПоНаходуНедоступно_КомандаУходитХарнесу()
    {
        var busy = false;
        await using var supervisor = Supervisor(extra: s => s.On(Methods.SessionCommand, request => busy
            ? FakeSupervisor.Fail(request, (int)RpcErrorCode.SessionBusy, "busy")
            : FakeSupervisor.Ok(request, "{}")));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var draft = PresentationTest.Draft(app.Shell!);
        var menu = draft.AgentCommands.Menu;
        Assert.Equal(["Прервать", "Переименовать", "Продолжить", "Перенести в новую сессию"], menu.Select(item => item.Title).ToArray()); // до id — свои пункты
        Assert.Null(draft.Panels.Context.CompactCommand); // «Сжать» панели — когда харнес подтвердит

        draft.Composer.Text = "Привет";
        await draft.SendCommand.ExecuteAsync();
        await PresentationTest.UntilAsync(() => menu.Count == 9);
        Assert.Equal(["Прервать", "Переименовать", "Продолжить", "Перенести в новую сессию", "", "/compact", "/context", "/cost", "/model"], menu.Select(item => item.Title).ToArray());
        Assert.Equal(MenuEntryKind.Separator, menu[4].Kind);
        Assert.Same(draft.InterruptCommand, menu[0].Command); // interrupt из списка — не дублируется своей командой
        Assert.Same(draft.HandoffCommand, menu[3].Command); // перенос — та же команда, что у сессии
        Assert.Equal(("инструкции", "модель"), (menu[5].Hint, menu[8].Hint));
        Assert.Same(menu[5].Command, draft.Panels.Context.CompactCommand); // «Сжать» панели — та же команда
        Assert.False(menu[7].Command!.CanExecute(null)); // ход старта идёт — slash недоступна

        supervisor.Event("s_1", 2, "textDelta", """{"text":"Думаю"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.False(menu[7].Command!.CanExecute(null)); // ход идёт — slash недоступна (иначе SESSION_BUSY)
        supervisor.Event("s_1", 3, "turnEnd", """{"durationMs":10,"stopReason":"endTurn"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.True(menu[7].Command!.CanExecute(null));

        busy = true; // супервизор всё же ответил SESSION_BUSY — заметка, не ошибка композера
        menu[7].Command!.Execute(null);
        await PresentationTest.UntilAsync(() => draft.AgentCommands.Note is not null);
        Assert.Equal("Предыдущий ход ещё идёт — команда не отправлена.", draft.AgentCommands.Note);
        Assert.Null(draft.Composer.Error);

        busy = false;
        await ((RharnessCommand)menu[7].Command!).ExecuteAsync();
        var call = PresentationTest.Params(supervisor.Requests.Where(r => r.Method == Methods.SessionCommand).Last(), ProtocolJson.Wire.SessionCommandParams);
        Assert.Equal(("s_1", "cost", (string?)null), (call.SessionId, call.Command, call.Args));
        Assert.Null(draft.AgentCommands.Note); // заметка гаснет при следующей команде
    }

    [Fact]
    public async Task CompactBoundary_СтрокаВТранскрипте_ФорматКороткихТокенов()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var draft = PresentationTest.Draft(app.Shell!);
        draft.Composer.Text = "Привет";
        await draft.SendCommand.ExecuteAsync();
        supervisor.Event("s_1", 2, "compactBoundary", """{"trigger":"manual","preTokens":25421,"postTokens":1891,"durationMs":32700}""");
        await PresentationTest.BarrierAsync(app.Client!);
        var item = Assert.IsType<CompactBoundaryItem>(draft.Transcript.Last());
        Assert.Equal("Контекст сжат (/compact): 25k → 2k · 32 с", item.Summary);
        supervisor.Event("s_1", 3, "compactBoundary", """{"trigger":"auto","preTokens":198000}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Equal("Контекст сжат: 198k → —", ((CompactBoundaryItem)draft.Transcript.Last()).Summary);
        Assert.Equal(("999", "1k", "12k", "198k"), (Formatting.TokensShort(999), Formatting.TokensShort(1000), Formatting.TokensShort(12345), Formatting.TokensShort(198000)));
    }
}
