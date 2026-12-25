using System.Net;
using Rharness.Supervisor.Accounts;

namespace Rharness.Supervisor.Tests.Accounts;

/// <summary>Кэш списка моделей по id аккаунта: 10 минут, refresh мимо кэша, смена ключа/удаление сбрасывают.</summary>
public class ProviderClientCacheTests
{
    [Fact]
    public void Помнить_ЧитатьПокаСвеже_Истекло_Забыть()
    {
        var client = new ProviderClient(CapturingHttpHandler.Json(HttpStatusCode.OK, "{}").CreateClient);
        IReadOnlyList<ProviderModel> models = [new("glm-4.6", null)];

        Assert.False(client.TryGetCached("acc_1", out _, out _));
        var fetchedAt = DateTimeOffset.UtcNow;
        client.Remember("acc_1", models, fetchedAt);
        Assert.True(client.TryGetCached("acc_1", out var cached, out var at));
        Assert.Same(models, cached);
        Assert.Equal(fetchedAt, at);

        client.Remember("acc_2", models, DateTimeOffset.UtcNow - ProviderClient.CacheTtl - TimeSpan.FromSeconds(1));
        Assert.False(client.TryGetCached("acc_2", out _, out _)); // старше 10 минут — не отдаём

        client.Forget("acc_1");
        Assert.False(client.TryGetCached("acc_1", out _, out _));
        client.Forget("acc_1"); // идемпотентно
    }
}
