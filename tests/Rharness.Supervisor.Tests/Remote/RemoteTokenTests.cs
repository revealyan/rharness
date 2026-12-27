using Rharness.Supervisor.Remote;

namespace Rharness.Supervisor.Tests.Remote;

/// <summary>R0.10a: секрет доступа — длина и алфавит base64url, уникальность, сравнение постоянное время (чужой / пустой / null / иной длины), маска для лога.</summary>
public class RemoteTokenTests
{
    [Fact]
    public void Новый_256Бит_Base64url_БезPadding()
    {
        for (var i = 0; i < 20; i++)
        {
            var token = RemoteToken.New();
            Assert.Equal(43, token.Length); // 32 байта → 43 символа без «=»
            Assert.All(token, c => Assert.Contains(c, RemoteToken.Alphabet));
            Assert.DoesNotContain("=", token);
        }
    }

    [Fact]
    public void Новый_КаждыйРазРазный()
    {
        var tokens = Enumerable.Range(0, 200).Select(_ => RemoteToken.New()).ToArray();
        Assert.Equal(200, tokens.Distinct().Count());
    }

    [Fact]
    public void Matches_СвойТокен_True_Чужой_Null_ИнаяДлина_False()
    {
        var token = RemoteToken.New();
        Assert.True(RemoteToken.Matches(token, token));
        Assert.False(RemoteToken.Matches(token[..^1] + (token[^1] == 'a' ? 'b' : 'a'), token));
        Assert.False(RemoteToken.Matches(token + "x", token));
        Assert.False(RemoteToken.Matches(token[..10], token));
        Assert.False(RemoteToken.Matches(string.Empty, token));
        Assert.False(RemoteToken.Matches(null, token));
    }

    [Fact]
    public void Маска_ПоказываетТолькоХвост()
    {
        var token = RemoteToken.New();
        var mask = RemoteToken.Mask(token);
        Assert.Equal("…" + token[^4..], mask);
        Assert.DoesNotContain(token[..20], mask);
    }
}
