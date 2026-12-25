using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Поповер контекста (кадр H): «X / Y токенов» рядом с процентом; без окна — прочерк.</summary>
public class UsageViewModelTests
{
    [Fact]
    public void ТокеныКонтекста_ИзрасходованоИзОкна_БезОкнаПрочерк()
    {
        var usage = new UsageViewModel();
        Assert.Equal("—", usage.ContextTokensText);

        usage.Apply(new UsageEvent("s_1", 1, DateTime.UtcNow, 82400, 1200, ContextUsedTokens: 82400, ContextWindowTokens: 200000));
        Assert.Equal($"{Formatting.Tokens(82400)} / {Formatting.Tokens(200000)} токенов", usage.ContextTokensText);
        Assert.Equal("41%", usage.ContextText);

        usage.Apply(new UsageEvent("s_1", 2, DateTime.UtcNow, 82400, 1200, ContextUsedTokens: 82400)); // окно харнес не прислал
        Assert.Equal("—", usage.ContextTokensText);
        Assert.Equal(string.Empty, usage.ContextText);
    }
}
