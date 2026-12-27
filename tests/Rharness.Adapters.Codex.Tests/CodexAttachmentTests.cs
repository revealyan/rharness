using System.Text.Json;
using Rharness.Adapters;
using Rharness.Adapters.Codex;
using Rharness.Protocol;

namespace Rharness.Adapters.Codex.Tests;

/// <summary>Вложения (R0.4) для Codex app-server: UserInput <c>image</c> с data-URL для картинок, <c>text</c> для текстовых файлов, бинарное не-картинка — отказ до хода.</summary>
public class CodexAttachmentTests
{
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    [Fact]
    public async Task Картинка_ЭлементImageСDataUrl_ПодпискаТекстом()
    {
        var png = new Attachment("shot.png", "image/png", 68, Png);
        var (launcher, _, _, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec(prompt: "Что на картинке?", attachments: [png]));
        var turn = await CodexTestRun.WaitForFrameAsync(launcher.Server, "turn/start");

        var input = turn.Get("params")!.Value.Get("input")!.Value;
        Assert.Equal("""[{"type":"text","text":"Что на картинке?","text_elements":[]},{"type":"image","image":{"url":"data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg=="}}]""", input.GetRawText());
    }

    [Fact]
    public async Task ТекстовыйФайл_ЭлементTextССодержимым_БлокТратитсяДо1Мб()
    {
        var notes = new Attachment("notes.md", "text/markdown", 5, Convert.ToBase64String("Заметка"u8.ToArray()));
        var (launcher, adapter, _, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());
        await adapter.SendMessageAsync(new UserInput("Глянь", [notes]), TestContext.Current.CancellationToken);
        var turn = await CodexTestRun.WaitForFrameAsync(launcher.Server, "turn/start");

        var input = turn.Get("params")!.Value.Get("input")!.Value;
        Assert.Equal("text", input[1].String("type"));
        Assert.Equal("Файл notes.md:\nЗаметка", input[1].String("text"));
    }

    [Fact]
    public async Task БинарныйНеКартинка_ОтказДоЗапуска()
    {
        var bin = new Attachment("data.bin", "application/octet-stream", 4, Convert.ToBase64String(new byte[] { 0, 1, 2, 3 }));
        var launcher = new FakeAppServerLauncher();
        var adapter = new CodexAdapter(launcher);

        var error = await Assert.ThrowsAsync<HarnessAttachmentException>(() =>
            adapter.StartAsync(CodexTestRun.Spec(attachments: [bin]), TestContext.Current.CancellationToken));

        Assert.Equal((HarnessAttachmentException.Unsupported, "data.bin"), (error.Reason, error.Name));
        Assert.Empty(launcher.Server.Requests); // рукопожатие не началось
    }

    [Fact]
    public async Task ВложениеБезДанных_InvalidData()
    {
        var empty = new Attachment("x.png", "image/png", 0);
        var (_, adapter, _, _) = await CodexTestRun.StartAsync(CodexTestRun.Spec());

        var error = await Assert.ThrowsAsync<HarnessAttachmentException>(() =>
            adapter.SendMessageAsync(new UserInput("x", [empty]), TestContext.Current.CancellationToken));
        Assert.Equal(HarnessAttachmentException.InvalidData, error.Reason);
    }

    [Fact]
    public void КартинаПоMime_НюхаемСодержимоеУТекста()
    {
        Assert.True(CodexAttachments.IsImage(new Attachment("a.jpg", "image/jpeg", 1, "AA==")));
        Assert.False(CodexAttachments.IsImage(new Attachment("a.bmp", "image/bmp", 1, "AA==")));
        var nul = new Attachment("a.txt", "text/plain", 2, Convert.ToBase64String(new byte[] { 65, 0 }));
        Assert.Throws<HarnessAttachmentException>(() => CodexAttachments.Check([nul])); // NUL в тексте — бинарное
        var utf16 = new Attachment("a.txt", "text/plain", 4, Convert.ToBase64String(new byte[] { 0xFF, 0xFE, 65, 0 }));
        CodexAttachments.Check([utf16]);
    }
}
