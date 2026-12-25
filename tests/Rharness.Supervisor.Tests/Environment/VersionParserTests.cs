using Rharness.Supervisor.Env;

namespace Rharness.Supervisor.Tests.Env;

/// <summary>Версия — из реальных выводов инструментов на машине владельца (2026-12-25), плюс UTF-16 от wsl.exe.</summary>
public class VersionParserTests
{
    [Theory]
    [InlineData("git version 2.53.0.windows.1\r\n", "2.53.0.windows.1")]
    [InlineData("Docker version 29.2.1, build a5c7197\r\n", "29.2.1")]
    [InlineData("v24.19.0\r\n", "24.19.0")]
    [InlineData("11.17.0\r\n", "11.17.0")]
    [InlineData("Python 3.12.10\r\n", "3.12.10")]
    [InlineData("uv 0.12.7 (61291a8ca 2026-08-27 x86_64-pc-windows-msvc)\r\n", "0.12.7")]
    [InlineData("gh version 2.101.0 (2026-09-15)\r\nhttps://github.com/cli/cli/releases/tag/v2.101.0\r\n", "2.101.0")]
    [InlineData("GNU bash, version 5.2.37(1)-release (x86_64-pc-msys)\r\nCopyright (C) 2022\r\n", "5.2.37")]
    [InlineData("ripgrep 14.1.0\r\nfeatures:+pcre2\r\n", "14.1.0")]
    [InlineData("\r\n  7.7.1  \r\n", "7.7.1")]
    public void Parse_ПерваяСтрокаБезПрефикса(string output, string expected)
    {
        Assert.Equal(expected, VersionParser.Parse(output));
    }

    [Fact]
    public void Parse_WslПишетUtf16ЧитаетсяКакUtf8_ИменаЧерезЗапятую()
    {
        var output = "d\0o\0c\0k\0e\0r\0-\0d\0e\0s\0k\0t\0o\0p\0\r\0\n\0U\0b\0u\0n\0t\0u\0-\0" + "2\0" + "4\0.\0" + "0\0" + "4\0\r\0\n\0";

        Assert.Equal("docker-desktop, Ubuntu-24.04", VersionParser.Parse(output));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\r\n\r\n")]
    [InlineData(" \r\n")]
    [InlineData("\0\0\0\0")]
    public void Parse_Пусто_Null(string output)
    {
        Assert.Null(VersionParser.Parse(output));
    }

    [Fact]
    public void Parse_ДлинноеБезЧисла_Обрезается()
    {
        var output = new string('x', 200) + " no numbers here";

        var version = VersionParser.Parse(output);

        Assert.Equal(VersionParser.MaxLength + 1, version!.Length);
        Assert.EndsWith("…", version);
    }
}
