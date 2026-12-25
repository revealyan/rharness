using System.Text;
using Rharness.Protocol;
using Rharness.Supervisor.Files;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Files;

/// <summary>files/read: кодировки по BOM и проверке UTF-8, бинарность по NUL, усечение по maxBytes, язык по расширению.</summary>
public class FileReadTests : IDisposable
{
    private readonly TempProject _project = new();

    public void Dispose() => _project.Dispose();

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Utf8БезBom_КириллицаЯзык()
    {
        var file = _project.File("src/Program.cs", "class A { /* привет */ }\n");

        var result = await FileText.ReadAsync(file, "src/Program.cs", null, Ct);

        Assert.Equal(new FilesReadResult("src/Program.cs", new FileInfo(file).Length, false, "class A { /* привет */ }\n", FileEncoding.Utf8, false, "csharp"), result);
    }

    [Fact]
    public async Task Utf8СBom_Utf16LE_Utf16BE_Latin1()
    {
        var bom = _project.Bytes("bom.txt", [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("текст")]);
        var le = _project.Bytes("le.txt", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("привет")]);
        var be = _project.Bytes("be.txt", [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes("привет")]);
        var latin = _project.Bytes("latin.txt", [0xCA, 0xE0, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2]); // «Привет» в CP1252-байтах → latin1 один к одному

        Assert.Equal((FileEncoding.Utf8Bom, "текст"), (await FileText.ReadAsync(bom, "bom.txt", null, Ct)).Text());
        Assert.Equal((FileEncoding.Utf16, "привет"), (await FileText.ReadAsync(le, "le.txt", null, Ct)).Text());
        Assert.Equal((FileEncoding.Utf16, "привет"), (await FileText.ReadAsync(be, "be.txt", null, Ct)).Text());
        var latinResult = await FileText.ReadAsync(latin, "latin.txt", null, Ct);
        Assert.Equal(FileEncoding.Latin1, latinResult.Encoding); // байты один к одному, не U+FFFD
        Assert.Equal(new byte[] { 0xCA, 0xE0, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2 }, latinResult.Content!.Select(c => (byte)c).ToArray());
    }

    [Fact]
    public async Task Utf16СНулами_Текст_БинарныйПоNul_БинарныйMime()
    {
        var utf16 = _project.Bytes("u16.txt", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("a\u0000b")]); // NUL внутри — но BOM UTF-16
        var binary = _project.Bytes("data.bin", [0x01, 0x02, 0x00, 0x03, .. new byte[9000], 0x05]); // NUL в первых 8 КБ
        var lateNul = _project.Bytes("late.txt", [.. new byte[9000].Select((_, i) => (byte)('a' + i % 26)), 0x00]); // NUL только после 8 КБ → текст
        var png = _project.Bytes("pic.png", [0x89, 0x50, 0x4E, 0x47, 0x00, 0x00]);

        var u16 = await FileText.ReadAsync(utf16, "u16.txt", null, Ct);
        Assert.Equal(("a\u0000b", FileEncoding.Utf16), (u16.Content, u16.Encoding));
        var bin = await FileText.ReadAsync(binary, "data.bin", null, Ct);
        Assert.Equal(new FilesReadResult("data.bin", new FileInfo(binary).Length, true, Mime: "application/octet-stream"), bin);
        Assert.False((await FileText.ReadAsync(lateNul, "late.txt", null, Ct)).Binary);
        var image = await FileText.ReadAsync(png, "pic.png", null, Ct);
        Assert.Equal(("image/png", true), (image.Mime, image.Binary));
    }

    [Fact]
    public async Task УсечениеПоMaxBytes_ПолнаЯДлинаНаМесте()
    {
        var text = string.Concat(Enumerable.Repeat("строка\n", 2000)); // 14 000 байт
        var file = _project.File("big.log", text);

        var result = await FileText.ReadAsync(file, "big.log", 4096, Ct);

        Assert.Equal((26000L, true, 4095), (result.Size, result.Truncated, Encoding.UTF8.GetByteCount(result.Content!))); // срез упал на половину «с» — она убрана
        var whole = await FileText.ReadAsync(file, "big.log", null, Ct); // по умолчанию 1 МБ — хватает
        Assert.False(whole.Truncated);
        Assert.Equal(8 * 1024 * 1024, FileText.LimitOf(int.MaxValue)); // потолок 8 МБ
    }

    [Fact]
    public async Task ПустойФайл_ОбрезанныйМногобайтныйХвост_СпецИмена()
    {
        var empty = _project.Bytes("empty.txt", []);
        Assert.Equal((0L, "", FileEncoding.Utf8), (await FileText.ReadAsync(empty, "empty.txt", null, Ct)).Size_Content_Encoding());

        var cut = Encoding.UTF8.GetBytes("абв")[..5]; // оборван посередине «б»
        var result = FileText.Decode("cut.md", cut, 7, truncated: true);
        Assert.Equal(("аб", FileEncoding.Utf8, "markdown"), (result.Content, result.Encoding, result.Language)); // «в» оборвано — убрано

        Assert.Equal("dockerfile", FileTypes.LanguageOf("src/Dockerfile"));
        Assert.Equal("xml", FileTypes.LanguageOf("Rharness.slnx"));
        Assert.Equal("plaintext", FileTypes.LanguageOf("notes.txt"));
        Assert.Null(FileTypes.LanguageOf("noext"));
        Assert.Equal("image/svg+xml", FileTypes.MimeOf("i.svg"));
        Assert.Equal(FileTypes.DefaultMime, FileTypes.MimeOf("x.unknown"));
    }
}

internal static class ReadResultExtensions
{
    public static (FileEncoding Encoding, string Content) Text(this FilesReadResult r) => (r.Encoding!.Value, r.Content!);

    public static (long Size, string Content, FileEncoding Encoding) Size_Content_Encoding(this FilesReadResult r) => (r.Size, r.Content!, r.Encoding!.Value);
}
