using System.Text;
using System.Text.Json;
using Rharness.Adapters;
using Rharness.Adapters.Claude;
using Rharness.Protocol;

namespace Rharness.Adapters.Claude.Tests;

/// <summary>
/// R0.4: вложения в кадре user на stdin (docs/protocol.md, раздел 8): картинка — content-блок <c>image</c> с base64-источником,
/// текстовый файл — блок «Файл <name>:» с содержимым, порядок — как в сообщении; бинарный не-картинка отвергается до записи.
/// Формы — живые пробы CLI 2.1.229 (картинка с подписью и без текста приняты, ответ по содержимому).
/// </summary>
public class ClaudeAttachmentTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static string PngBase64 => Convert.ToBase64String(AdapterTestRun.FixtureBytes("red-square.png"));

    private static Attachment Png(string? path = null) => new("red-square.png", "image/png", 157, PngBase64, path);

    private static Attachment Text(string name, string text, string mime = "text/plain", string? path = null) =>
        new(name, mime, text.Length, Convert.ToBase64String(Encoding.UTF8.GetBytes(text)), path);

    /// <summary>Запуск без промпта → init → сообщение → ответ → конец потока; возвращает всё, что ушло в stdin.</summary>
    private static async Task<(FakeHarnessProcess Process, List<SessionEvent> Events)> SendAsync(UserInput input)
    {
        var lines = AdapterTestRun.Fixture("text-turn.jsonl");
        var launcher = new FakeProcessLauncher(0, "", lines[0], new AwaitStdin(), lines[3], lines[5]);
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(AdapterTestRun.Spec(), TestContext.Current.CancellationToken);
        await run.Init.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await adapter.SendMessageAsync(input, TestContext.Current.CancellationToken);
        return (launcher.Process!, await AdapterTestRun.CollectAsync(run.Events));
    }

    private static JsonElement Content(string stdin) =>
        JsonDocument.Parse(stdin.Trim()).RootElement.GetProperty("message").GetProperty("content");

    [Fact]
    public async Task Картинка_ТекстПотомImage_ИсточникBase64()
    {
        var (process, events) = await SendAsync(new UserInput("Что на картинке?", [Png()]));

        var content = Content(process.StdinText);
        Assert.Equal(JsonValueKind.Array, content.ValueKind);
        Assert.Equal(2, content.GetArrayLength());
        Assert.Equal(("text", "Что на картинке?"), (content[0].GetProperty("type").GetString(), content[0].GetProperty("text").GetString()));
        var source = content[1].GetProperty("source");
        Assert.Equal(("image", "base64", "image/png", PngBase64), (content[1].GetProperty("type").GetString(), source.GetProperty("type").GetString(), source.GetProperty("media_type").GetString(), source.GetProperty("data").GetString()));
        Assert.Equal([Kinds.ProcessState, Kinds.TextDelta, Kinds.Usage, Kinds.TurnEnd, Kinds.ProcessState, Kinds.SessionEnd], AdapterTestRun.KindsOf(events));
    }

    [Fact]
    public async Task ТекстовыйФайл_БлокФайлИмя_Содержимое_ПутьВЗаголовке()
    {
        var (process, _) = await SendAsync(new UserInput("Вот заметки", [Text("notes.txt", "Первая строка\nВторая", path: "docs/notes.txt")]));

        var content = Content(process.StdinText);
        Assert.Equal(2, content.GetArrayLength());
        Assert.Equal("Файл notes.txt (docs/notes.txt):\nПервая строка\nВторая", content[1].GetProperty("text").GetString());
        Assert.Equal("text", content[1].GetProperty("type").GetString());
    }

    [Fact]
    public async Task ПорядокБлоков_КакВоВложениях_КартинкаMJpegНормализуется()
    {
        var jpeg = new Attachment("photo.JPG", "IMAGE/JPEG", 4, "AAAA");
        var (process, _) = await SendAsync(new UserInput("Смотри", [jpeg, Text("a.txt", "A"), Png(), Text("b.txt", "B")]));

        var content = Content(process.StdinText);
        Assert.Equal(new[] { "text", "image", "text", "image", "text" }, content.EnumerateArray().Select(b => b.GetProperty("type").GetString()).ToArray());
        Assert.Equal("image/jpeg", content[1].GetProperty("source").GetProperty("media_type").GetString());
        Assert.Equal("Файл a.txt:\nA", content[2].GetProperty("text").GetString());
        Assert.Equal("Файл b.txt:\nB", content[4].GetProperty("text").GetString());
    }

    [Fact]
    public async Task КартинкаБезТекста_ОдинБлокImage()
    {
        var (process, _) = await SendAsync(new UserInput("", [Png()]));

        var content = Content(process.StdinText);
        Assert.Equal(1, content.GetArrayLength());
        Assert.Equal("image", content[0].GetProperty("type").GetString());
    }

    [Fact]
    public async Task БезВложений_ContentСтрокойКакРаньше()
    {
        var (process, _) = await SendAsync(new UserInput("Просто текст", []));

        Assert.Equal("""{"type":"user","message":{"role":"user","content":"Просто текст"}}""", process.StdinText.Trim());
    }

    [Fact]
    public async Task ПромптЗапускаСВложением_КадрПриСтарте()
    {
        var lines = AdapterTestRun.Fixture("text-turn.jsonl");
        var launcher = new FakeProcessLauncher(lines);
        var adapter = new ClaudeAdapter(launcher);
        var spec = AdapterTestRun.Spec(prompt: "Опиши") with { PromptAttachments = [Png()] };
        await AdapterTestRun.CollectAsync((await adapter.StartAsync(spec, TestContext.Current.CancellationToken)).Events);

        var content = Content(launcher.Process!.StdinText);
        Assert.Equal(("text", "Опиши"), (content[0].GetProperty("type").GetString(), content[0].GetProperty("text").GetString()));
        Assert.Equal("image", content[1].GetProperty("type").GetString());
    }

    [Fact]
    public async Task БинарныйФайл_Check_БросаетUnsupported_ВStdinНичего()
    {
        var pdf = new Attachment("doc.pdf", "application/pdf", 8, "JVBERi0xLjQK");
        var ex = Assert.Throws<HarnessAttachmentException>(() => ClaudeInputWriter.Check([Png(), pdf]));
        Assert.Equal((HarnessAttachmentException.Unsupported, "doc.pdf"), (ex.Reason, ex.Name));

        var lines = AdapterTestRun.Fixture("text-turn.jsonl");
        var launcher = new FakeProcessLauncher(0, "", lines[0], new AwaitStdin(), lines[3], lines[5]);
        var adapter = new ClaudeAdapter(launcher);
        var run = await adapter.StartAsync(AdapterTestRun.Spec(), TestContext.Current.CancellationToken);
        await run.Init.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        var viaAdapter = Assert.Throws<HarnessAttachmentException>(() => adapter.CheckAttachments([pdf]));
        Assert.Equal("doc.pdf", viaAdapter.Name);
        await Assert.ThrowsAsync<HarnessAttachmentException>(() => adapter.SendMessageAsync(new UserInput("x", [pdf]), TestContext.Current.CancellationToken));
        Assert.Empty(launcher.Process!.StdinText);
    }

    [Theory]
    [InlineData("image/png", "a.png", AttachmentKind.Image)]
    [InlineData("image/webp", "a", AttachmentKind.Image)]
    [InlineData("image/bmp", "a.bmp", AttachmentKind.Binary)]      // API не принимает
    [InlineData("image/tiff", "a.tiff", AttachmentKind.Binary)]
    [InlineData("image/svg+xml", "a.svg", AttachmentKind.Text)]
    [InlineData("text/plain", "a.txt", AttachmentKind.Text)]
    [InlineData("application/json", "a", AttachmentKind.Text)]
    [InlineData("application/octet-stream", "Program.cs", AttachmentKind.Text)]   // mime неизвестен — по расширению
    [InlineData("application/octet-stream", "data.bin", AttachmentKind.Binary)]    // и по содержимому: NUL
    [InlineData("", "x.yaml", AttachmentKind.Text)]
    public void Классификация_MimeРасширениеСодержимое(string mime, string name, int expectedKind)
    {
        var expected = (AttachmentKind)expectedKind;
        var bytes = expected == AttachmentKind.Binary ? new byte[] { 65, 0, 66 } : "text"u8.ToArray();
        Assert.Equal(expected, ClaudeAttachments.Classify(new Attachment(name, mime, bytes.Length, Convert.ToBase64String(bytes))));
    }

    [Fact]
    public void Классификация_NulВТекстовомMime_Бинарное_Utf16ПоБом_Читается()
    {
        var nul = new Attachment("log.txt", "text/plain", 3, Convert.ToBase64String(new byte[] { 65, 0, 66 }));
        Assert.Equal(AttachmentKind.Binary, ClaudeAttachments.Classify(nul));
        var utf16 = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Привет")).ToArray();
        Assert.Equal("Привет", ClaudeAttachments.DecodeText(utf16));
        Assert.Equal("Привет", ClaudeAttachments.DecodeText(Encoding.UTF8.GetBytes("Привет")));
        Assert.Equal("Привет", ClaudeAttachments.DecodeText(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes("Привет")).ToArray()));
    }

    [Fact]
    public void ТекстовыйФайл_Больше1МБ_ОбрезаетсяСПометкой()
    {
        var big = new string('x', ClaudeAttachments.MaxTextChars + 5000);
        var block = ClaudeAttachments.TextBlock(Text("big.log", big, path: "logs/big.log"));

        Assert.EndsWith("…(файл обрезан до 1 МБ; целиком — logs/big.log)", block, StringComparison.Ordinal);
        Assert.True(block.Length < ClaudeAttachments.MaxTextChars + 200);
        Assert.Equal("Файл big.log (logs/big.log):\n" + new string('x', ClaudeAttachments.MaxTextChars) + "\n\n…(файл обрезан до 1 МБ; целиком — logs/big.log)", block);
    }
}
