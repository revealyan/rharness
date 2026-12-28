using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// R0.4b: вложения (features 1.17). Композер: чипы добавляются и убираются, лимиты канала — до отправки. Отправка: <c>session/start</c>
/// и <c>sendMessage</c> несут <c>attachments</c> (base64), в транскрипте — эскиз с данными (сессия помнит байты по имени) и чипы
/// файлов. Харнес не принял (-32602 <c>unsupportedAttachment</c>) — красная строка, реплика снята, текст и чипы в композере.
/// Из истории — только имена: заглушка «файл».
/// </summary>
public partial class SessionViewModelTests
{
    /// <summary>Байты «картинки» — потоку теста всё равно, декодирует ли их Avalonia; важно, что они те же.</summary>
    private static byte[] Png() => [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4, 5, 6, 7, 8, 9];

    private static Attachment Image(string name = "red.png") => new(name, "image/png", Png().Length, Convert.ToBase64String(Png()), @"C:\tmp\red.png");

    private static Attachment Text(string name = "notes.txt") => new(name, "text/plain", 5, Convert.ToBase64String("привет"u8));

    [Fact]
    public async Task Вложения_ЧипыДобавляютсяУбираются_ЛимитыДоОтправки_КартинкаБезТекстаОтправляется()
    {
        var composer = new ComposerViewModel();
        Assert.False(composer.CanSend);
        Assert.False(composer.HasAttachments);

        Assert.True(composer.TryAdd(Image()));
        Assert.True(composer.TryAdd(Text()));
        Assert.Equal(["red.png", "notes.txt"], composer.Attachments.Select(item => item.Name).ToArray());
        Assert.Equal(["картинка", "файл"], composer.Attachments.Select(item => item.KindText).ToArray());
        Assert.True(composer.CanSend); // картинка без подписи — тоже сообщение
        Assert.Null(composer.Error);
        var channel = composer.TakeAttachments()!;
        Assert.Equal(2, channel.Count);
        Assert.Equal("image/png", channel[0].Mime);
        Assert.Equal(13, AttachmentLimits.DecodedSize(channel[0].DataBase64));

        var chip = composer.Attachments[0];
        Assert.True(chip.RemoveCommand.CanExecute);
        await chip.RemoveCommand.ExecuteAsync(); // «✕»
        Assert.Equal(["notes.txt"], composer.Attachments.Select(item => item.Name).ToArray());
        Assert.True(composer.CanSend);

        composer.ClearAttachments();
        Assert.False(composer.HasAttachments);
        Assert.False(composer.CanSend);
        Assert.Null(composer.TakeAttachments());
    }

    [Fact]
    public void Вложения_СверхЛимитаКанала_ОтказСтрокой_СуммарныйТоже()
    {
        var composer = new ComposerViewModel();
        var big = new Attachment("big.png", "image/png", AttachmentLimits.MaxFileBytes + 1, Convert.ToBase64String(Png()));
        Assert.False(composer.TryAdd(big));
        Assert.Equal(AttachmentFiles.TooLarge("big.png", big.SizeBytes), composer.Error);
        Assert.Empty(composer.Attachments);

        const long nine = 9 * 1024 * 1024;
        Assert.True(composer.TryAdd(new Attachment("a.bin", "application/octet-stream", nine, Convert.ToBase64String(Png()))));
        Assert.True(composer.TryAdd(new Attachment("b.bin", "application/octet-stream", nine, Convert.ToBase64String(Png()))));
        Assert.False(composer.TryAdd(new Attachment("c.bin", "application/octet-stream", nine, Convert.ToBase64String(Png()))));
        Assert.Contains("25 МБ", composer.Error); // 9 + 9 + 9 > 25 суммарно
        Assert.Equal(2, composer.Attachments.Count);
        Assert.Equal("Харнес не примет «x.bin» — картинки png/jpeg/gif/webp и текстовые файлы; бинарное не передать.", ComposerViewModel.DescribeAttachmentError("unsupportedAttachment", "x.bin"));
    }

    [Fact]
    public async Task Вложения_ПервыйХод_СтартСВложениями_ЭскизСДанными_ВторойХодSendMessageСФайлом()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = PresentationTest.Draft(app.Shell!);
        session.Composer.TryAdd(Image());
        session.Composer.Text = "Что на картинке?";
        await session.SendCommand.ExecuteAsync();

        var start = supervisor.Request(Methods.SessionStart).Params!.Value.GetRawText();
        Assert.Contains("\"attachments\":[{\"name\":\"red.png\",\"mime\":\"image/png\",\"sizeBytes\":13,\"dataBase64\":\"", start);
        var message = Assert.Single(session.Transcript.OfType<UserMessageItem>());
        var image = Assert.Single(message.Images);
        Assert.True(image.HasData);
        Assert.Equal(Png(), image.Data);
        Assert.False(message.HasFiles);
        Assert.Empty(session.Composer.Attachments); // после отправки чипы пусты, байты помнит сессия
        Assert.Equal(Png(), session.AttachmentData("red.png"));

        supervisor.Event("s_1", 1, "turnEnd", """{"durationMs":10,"stopReason":"endTurn"}""");
        await PresentationTest.UntilAsync(() => !session.IsRunning);
        session.Composer.TryAdd(Text());
        session.Composer.Text = "Вот заметки";
        await session.SendCommand.ExecuteAsync();
        var send = supervisor.Request(Methods.SessionSendMessage).Params!.Value.GetRawText();
        Assert.Contains("\"attachments\":[{\"name\":\"notes.txt\",\"mime\":\"text/plain\"", send);
        var second = session.Transcript.OfType<UserMessageItem>().Last();
        Assert.False(second.HasImages);
        Assert.Equal(["notes.txt"], second.Files.Select(file => file.Name).ToArray());
        Assert.Null(session.AttachmentData("нет-такого.png"));
    }

    [Fact]
    public async Task Вложения_ХарнесНеПринял_32602_КраснаяСтрокаРепликаСнята_ВозвратВКомпозер()
    {
        await using var supervisor = Supervisor(extra: s => s.On(Methods.SessionSendMessage, request =>
            FakeSupervisor.Fail(request, -32602, "unsupported attachment", """{"field":"attachments","reason":"unsupportedAttachment","name":"x.bin"}""")));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = PresentationTest.Draft(app.Shell!);
        session.Composer.Text = "Привет";
        await session.SendCommand.ExecuteAsync();
        supervisor.Event("s_1", 1, Kinds.UserMessage, """{"text":"Привет"}"""); // эхо — реплика ушла харнесу
        supervisor.Event("s_1", 2, Kinds.TurnEnd, """{"durationMs":10,"stopReason":"endTurn"}""");
        await PresentationTest.UntilAsync(() => !session.IsRunning);

        session.Composer.TryAdd(new Attachment("x.bin", "application/octet-stream", 3, Convert.ToBase64String(Png())));
        session.Composer.Text = "обработай";
        await session.SendCommand.ExecuteAsync();
        await PresentationTest.UntilAsync(() => session.Composer.Error is not null);

        Assert.StartsWith("Харнес не примет «x.bin»", session.Composer.Error);
        Assert.Equal(["Привет"], session.Transcript.OfType<UserMessageItem>().Select(item => item.Text).ToArray()); // реплика снята
        Assert.Equal("обработай", session.Composer.Text);
        Assert.Equal(["x.bin"], session.Composer.Attachments.Select(item => item.Name).ToArray()); // чипы вернулись
        Assert.False(session.IsRunning);
        Assert.Equal(SessionState.Idle, session.State);
    }

    [Fact]
    public async Task Вложения_ИзИсторииТолькоИмена_ЗаглушкаФайл()
    {
        const string list =
            """{"sessions":[{"sessionId":"s_old","harness":"claude","accountId":"","projectPath":"C:\\work\\app","state":"exited","waitingForApproval":false,"createdAt":"2026-12-20T10:00:00.000Z","title":"Старая","source":"imported"}]}""";
        var history = $$"""{"events":[{{PresentationTest.EventParams("s_old", 1, Kinds.UserMessage, """{"text":"Смотри","attachments":[{"name":"old.png","mime":"image/png","sizeBytes":100},{"name":"a.txt","mime":"text/plain","sizeBytes":5}]}""")}},{{PresentationTest.EventParams("s_old", 2, Kinds.TurnEnd, """{"durationMs":1,"stopReason":"endTurn"}""")}}],"nextAfterSeq":null}""";
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.SessionList, list);
            s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
            s.On(Methods.AccountsList, """{"accounts":[]}""");
            s.On(Methods.SessionHistory, request => FakeSupervisor.Ok(request, history));
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var session = app.Shell!.Open(app.Shell.Projects.SelectMany(g => g.Sessions).Single());
        await PresentationTest.UntilAsync(() => session.HistoryLoaded);

        var message = Assert.Single(session.Transcript.OfType<UserMessageItem>());
        Assert.True(message.HasImages);
        Assert.True(message.HasFiles);
        Assert.False(message.Images[0].HasData); // данных нет — заглушка «файл»
        Assert.Equal(("old.png", "image/png"), (message.Images[0].Name, message.Images[0].Mime));
        Assert.Equal("a.txt", Assert.Single(message.Files).Name);
    }
}
