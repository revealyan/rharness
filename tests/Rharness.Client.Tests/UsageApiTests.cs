using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>
/// R0.8c: <c>AccountsApi.UsageAsync</c> — params (refresh пишется всегда, bool), ответ в DTO (enum источника строкой, окна,
/// ошибка без секрета), ошибка канала пробрасывается; уведомление <c>accounts/usageChanged</c> — одно событие в
/// <see cref="AccountsApi.UsageChanged"/> и <see cref="SupervisorClient.UsageChanged"/>.
/// </summary>
public class UsageApiTests
{
    private const string Usage =
        """{"accountId":"acc_1","fiveHour":{"usedPct":16.4,"resetsAt":"2026-12-29T10:04:30.108Z"},"weekly":{"usedPct":23.3,"resetsAt":"2027-01-04T10:19:17.999Z","utilization":23},"source":"zai","fetchedAt":"2026-12-26T10:00:00Z"}""";

    [Fact]
    public async Task Usage_ПараметрыИРезультат_КэшИRefresh_SourceNone_Безокон()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.AccountsUsage, r =>
            ClientTest.Params(r).GetProperty("accountId").GetString() == "acc_nope"
                ? RpcMessage.Failure(r.Id!.Value, new RpcError((int)RpcErrorCode.AccountNotFound, "account not found", ClientTest.Element("""{"accountId":"acc_nope"}""")))
                : RpcMessage.Success(r.Id!.Value, ClientTest.Element(Usage))));
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var usage = await client.Accounts.UsageAsync("acc_1", ct: ClientTest.Ct);
        Assert.Equal(("acc_1", UsageSource.Zai, 16.4, 23.3, 23.0, (string?)null), (usage.AccountId, usage.Source, usage.FiveHour!.UsedPct, usage.Weekly!.UsedPct, usage.Weekly.Utilization, usage.Error));
        Assert.Equal(new DateTime(2026, 12, 29, 10, 4, 30, 108, DateTimeKind.Utc), usage.FiveHour.ResetsAt);
        Assert.Equal("""{"accountId":"acc_1","refresh":false}""", supervisor.Request(Methods.AccountsUsage).Params!.Value.GetRawText()); // bool пишется всегда — как accounts/models

        await client.Accounts.UsageAsync("acc_1", refresh: true, ct: ClientTest.Ct);
        Assert.Equal("""{"accountId":"acc_1","refresh":true}""", supervisor.Requests.Last(r => r.Method == Methods.AccountsUsage).Params!.Value.GetRawText());

        var error = await Assert.ThrowsAsync<RpcException>(() => client.Accounts.UsageAsync("acc_nope", ct: ClientTest.Ct));
        Assert.Equal((int)RpcErrorCode.AccountNotFound, error.Code);
        Assert.Contains("\"acc_nope\"", error.Details!.Value.GetRawText());
    }

    [Fact]
    public async Task Usage_ИсточникNoneИОшибка_Читаются_БезОкон()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.AccountsUsage, r => RpcMessage.Success(r.Id!.Value,
            ClientTest.Element("""{"accountId":"acc_2","source":"oauth","fetchedAt":"2026-12-26T10:00:00Z","error":"Claude отклонил токен (HTTP 401) — откройте Claude Code."}"""))));
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var usage = await client.Accounts.UsageAsync("acc_2", ct: ClientTest.Ct);
        Assert.Equal((UsageSource.Oauth, (UsageWindow?)null, (UsageWindow?)null), (usage.Source, usage.FiveHour, usage.Weekly));
        Assert.Contains("401", usage.Error);
        Assert.Equal(new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc), usage.FetchedAt);
    }

    [Fact]
    public async Task UsageChanged_ОдноСобытиеВApiИФасаде()
    {
        await using var supervisor = new FakeSupervisor();
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);
        var fromApi = new List<AccountsUsageChangedNotification>();
        var fromFacade = new List<AccountsUsageChangedNotification>();
        client.Accounts.UsageChanged += fromApi.Add;
        client.UsageChanged += fromFacade.Add;

        supervisor.Notify(Methods.AccountsUsageChanged, $$"""{"accountId":"acc_1","usage":{{Usage}}}""");
        supervisor.Notify(Methods.AccountsUsageChanged, """{"accountId":"acc_2","usage":{"accountId":"acc_2","source":"none"}}""");
        await ClientTest.BarrierAsync(client);

        Assert.Equal(2, fromApi.Count);
        Assert.Equal(("acc_1", 16.4, UsageSource.Zai), (fromApi[0].AccountId, fromApi[0].Usage.FiveHour!.UsedPct, fromApi[0].Usage.Source));
        Assert.Equal(UsageSource.None, fromApi[1].Usage.Source);
        Assert.Same(fromApi[0], fromFacade[0]);
        Assert.Same(fromApi[1], fromFacade[1]);
    }
}
