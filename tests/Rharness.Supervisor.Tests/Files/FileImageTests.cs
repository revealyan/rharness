using Rharness.Protocol;
using Rharness.Supervisor.Files;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Files;

/// <summary>files/image: PNG-фикстура 1×1 в base64 с MIME и размерами; размеры из заголовков GIF/BMP/JPEG/WebP/ICO; лимит 10 МБ → -32023.</summary>
public class FileImageTests : IDisposable
{
    /// <summary>Прозрачный PNG 1×1, 70 байт.</summary>
    private static readonly byte[] PixelPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private readonly TempProject _project = new();

    public void Dispose() => _project.Dispose();

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task PngФикстура_Base64MimeРазмеры()
    {
        var file = _project.Bytes("img/pixel.png", PixelPng);

        var result = await FileImage.ReadAsync(file, "img/pixel.png", Ct);

        Assert.Equal(("image/png", 1, 1, Convert.ToBase64String(PixelPng)), (result.Mime, result.Width, result.Height, result.Base64));
    }

    [Fact]
    public async Task ЗаголовкиРазмеров_GifBmpJpegWebpIco_НеКартинкаNull()
    {
        Assert.Equal((800, 600), ImageDimensions.Read(Gif(800, 600)));
        Assert.Equal((1337, 298), ImageDimensions.Read([.. "BM"u8, .. new byte[16], .. BitConverter.GetBytes(1337), .. BitConverter.GetBytes(-298)])); // минус — строки сверху вниз
        Assert.Equal((32, 16), ImageDimensions.Read([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x10, 0x00, 0x20, 0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x00, 0x03, 0x11, 0x00])); // SOF0 после APP0
        Assert.Equal((640, 480), ImageDimensions.Read([.. "RIFF"u8, 0x20, 0x00, 0x00, 0x00, .. "WEBPVP8X"u8, 0x0A, 0x00, 0x00, 0x00, 0x00, 0x7F, 0x02, 0x00, 0xDF, 0x01, 0x00])); // 640-1, 480-1
        Assert.Equal((256, 256), ImageDimensions.Read([0, 0, 1, 0, 1, 0, 0, 0, .. "BM"u8, .. new byte[8]])); // ICO: 0 → 256
        Assert.Null(ImageDimensions.Read("это не картинка, просто байты"u8));
        Assert.Null(ImageDimensions.Read([]));

        var gif = _project.Bytes("anim.gif", Gif(320, 200));
        var svg = _project.File("logo.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        var unknown = _project.Bytes("photo.raw", new byte[] { 1, 2, 3 });
        var gifResult = await FileImage.ReadAsync(gif, "anim.gif", Ct);
        Assert.Equal(((int?)320, (int?)200), (gifResult.Width, gifResult.Height));
        var svgResult = await FileImage.ReadAsync(svg, "logo.svg", Ct);
        Assert.Equal(("image/svg+xml", (int?)null, (int?)null), (svgResult.Mime, svgResult.Width, svgResult.Height));
        Assert.Equal(FileTypes.DefaultMime, (await FileImage.ReadAsync(unknown, "photo.raw", Ct)).Mime);
    }

    [Fact]
    public async Task БольшеЛимита_FileTooLarge()
    {
        var big = _project.Bytes("huge.png", new byte[FileImage.MaxBytes + 1]);

        var error = await Assert.ThrowsAsync<RpcException>(() => FileImage.ReadAsync(big, "huge.png", Ct));

        Assert.Equal((int)RpcErrorCode.FileTooLarge, error.Error.Code);
        Assert.Equal($$"""{"path":"huge.png","size":{{FileImage.MaxBytes + 1}},"maxBytes":{{FileImage.MaxBytes}}}""", error.Error.Data!.Value.GetRawText());
    }

    private static byte[] Gif(int width, int height) => [.. "GIF89a"u8, (byte)(width & 0xFF), (byte)(width >> 8), (byte)(height & 0xFF), (byte)(height >> 8), .. new byte[10]];
}
