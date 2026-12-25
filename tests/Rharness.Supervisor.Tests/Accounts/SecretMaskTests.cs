using Rharness.Supervisor.Accounts;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>Маска: виден только хвост и известный префикс; короткий секрет не показывается вовсе.</summary>
public class SecretMaskTests
{
    [Theory]
    [InlineData("sk-ant-api03-abcdefghijklmnopqrstuvwxyz0123456789", "sk-…6789")]
    [InlineData("ghp_abcdefghijklmnopqrstuvwxyz0123456789", "…6789")]
    [InlineData("        trim-not-applied      xxxx", "…xxxx")]
    public void Of_ПоказываетПрефиксИллиТолькоХвост(string secret, string expected)
    {
        Assert.Equal(expected, SecretMask.Of(secret));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("sk-1234")]
    public void Of_КороткийИлиПустой_ТолькоМноготочие(string? secret)
    {
        Assert.Equal(SecretMask.Empty, SecretMask.Of(secret));
    }

    [Fact]
    public void Of_НеСодержитСерединуСекрета()
    {
        var secret = "sk-ant-api03-abcdefghijklmnopqrstuvwxyz0123456789";

        var mask = SecretMask.Of(secret);

        Assert.DoesNotContain("abcdefghijklmnopqrstuvwxyz", mask);
        Assert.DoesNotContain("ant-api03", mask);
    }
}
