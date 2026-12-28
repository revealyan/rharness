using Rharness.Presentation.Notifications;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// R0.4b: очередь и Esc-возврат (features 1.18, 1.19; ответ владельца 6). Реплика, отправленная во время хода, стоит в очереди
/// супервизора с пометкой «в очереди»; эхо <c>userMessage</c> снимает её. <c>session/userMessageReturned</c> (Esc / прервать):
/// реплика снимается из транскрипта, текст и чипы возвращаются в композер (с байтами картинок — их помнит сессия), Shell
/// показывает тост. Прерванный ход помнит отправленное — возвращается только не ушедшее: уведомление с чужим текстом ничего не трогает.
/// </summary>
public partial class SessionViewModelTests
{
    private static byte[] ShotPng() => [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4];

    /// <summary>Старт с ходом: «Привет» ушло харнесу (эхо), ход идёт.</summary>
    private static async Task<SessionViewModel> RunningSessionAsync(FakeSupervisor supervisor, AppViewModel app)
    {
        var session = PresentationTest.Draft(app.Shell!);
        session.Composer.Text = "Привет";
        await session.SendCommand.ExecuteAsync();
        supervisor.Event("s_1", 1, Kinds.UserMessage, """{"text":"Привет"}""");
        supervisor.Event("s_1", 2, Kinds.TextDelta, """{"text":"Думаю"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.True(session.IsRunning);
        return session;
    }

    [Fact]
    public async Task Очередь_СообщениеВоВремяХода_ВОчереди_ЭхоСнимаетПометку()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = await RunningSessionAsync(supervisor, app);

        session.Composer.Text = "Второе";
        await session.SendCommand.ExecuteAsync(); // ход идёт — реплика в очереди супервизора
        var queued = session.Transcript.OfType<UserMessageItem>().Last();
        Assert.Equal(("Второе", true), (queued.Text, queued.IsQueued));
        Assert.Equal(1, supervisor.Count(Methods.SessionSendMessage));

        supervisor.Event("s_1", 3, Kinds.TurnEnd, """{"durationMs":10,"stopReason":"endTurn"}""");
        supervisor.Event("s_1", 4, Kinds.UserMessage, """{"text":"Второе"}"""); // насос отправил — эхо
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.False(queued.IsQueued);
        Assert.Equal(2, session.Transcript.OfType<UserMessageItem>().Count()); // одна реплика, не две
    }

    [Fact]
    public async Task Esc_Возврат_РепликаСнята_ТекстИЧипыСБайтамиВКомпозер_Тост()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = await RunningSessionAsync(supervisor, app);
        var returned = 0;
        session.MessageReturned += _ => returned++;
        var toasts = new List<string>();
        app.Shell!.Notification += toasts.Add;

        session.Composer.TryAdd(new Attachment("shot.png", "image/png", 8, Convert.ToBase64String(ShotPng())));
        session.Composer.Text = "Глянь";
        await session.SendCommand.ExecuteAsync();
        Assert.Empty(session.Composer.Attachments);

        supervisor.Notify(Methods.SessionUserMessageReturned,
            """{"sessionId":"s_1","text":"Глянь","attachments":[{"name":"shot.png","mime":"image/png","sizeBytes":8}]}""");
        await PresentationTest.BarrierAsync(app.Client!);

        Assert.Equal(["Привет"], session.Transcript.OfType<UserMessageItem>().Select(item => item.Text).ToArray()); // реплика снята
        Assert.Equal("Глянь", session.Composer.Text);
        var chip = Assert.Single(session.Composer.Attachments); // чип вернулся — с байтами (их помнит сессия)
        Assert.Equal(("shot.png", Convert.ToBase64String(ShotPng())), (chip.Name, chip.DataBase64));
        Assert.True(session.IsRunning); // ход не трогали
        Assert.Equal(1, returned);
        Assert.Equal([ToastTexts.MessageReturned], toasts);
    }

    [Fact]
    public async Task Esc_Возврат_КомпозерНеПуст_ВозвращённоеВставляетсяПередНабранным()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = await RunningSessionAsync(supervisor, app);
        session.Composer.Text = "В очереди";
        await session.SendCommand.ExecuteAsync();
        session.Composer.Text = "уже печатаю"; // человек не ждёт и печатает дальше

        supervisor.Notify(Methods.SessionUserMessageReturned, """{"sessionId":"s_1","text":"В очереди"}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Equal("В очереди" + Environment.NewLine + "уже печатаю", session.Composer.Text);
        Assert.Equal(["Привет"], session.Transcript.OfType<UserMessageItem>().Select(item => item.Text).ToArray());
    }

    [Fact]
    public async Task Esc_Возврат_ЧужойТекстИлиУжеУшедшее_НичегоНеМеняет()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = await RunningSessionAsync(supervisor, app);
        var returned = 0;
        session.MessageReturned += _ => returned++;

        supervisor.Notify(Methods.SessionUserMessageReturned, """{"sessionId":"s_1","text":"Из remote control"}"""); // не наша
        supervisor.Notify(Methods.SessionUserMessageReturned, """{"sessionId":"s_1","text":"Привет"}"""); // уже ушло харнесу — ждущей нет
        await PresentationTest.BarrierAsync(app.Client!);

        Assert.Equal(string.Empty, session.Composer.Text);
        Assert.Single(session.Transcript.OfType<UserMessageItem>());
        Assert.Equal(0, returned);
    }
}
