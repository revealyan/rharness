using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rharness.Protocol;

namespace Rharness.Client.Tests;

/// <summary>R0.8a: accounts/create|update|delete|models и defaults/get|set — метод и params на проводе (секрет — только в create/update), result читается в DTO.</summary>
public class AccountsKeyApiTests
{
    private const string Created =
        """{"account":{"id":"acc_7f3a9c2d1e4b","harness":"claude","name":"Мой Z.ai","kind":"apiKey","status":"unknown","provider":"zai","baseUrl":"https://api.z.ai/api/anthropic","hasKey":true,"createdAt":"2026-12-26T10:00:00.000Z"}}""";

    [Fact]
    public async Task Create_Update_Delete_ПараметрыНаПроводе()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.AccountsCreate, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Created)));
            s.On(Methods.AccountsUpdate, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(Created)));
            s.On(Methods.AccountsDelete, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var created = await client.Accounts.CreateAsync(
            new AccountsCreateParams("Мой Z.ai", "claude", AccountKind.ApiKey, AccountProvider.Zai, "sk-zai-secret-0001", "https://api.z.ai/api/anthropic"), ClientTest.Ct);
        var createParams = ClientTest.Params(supervisor.Request(Methods.AccountsCreate));
        Assert.True(ClientTest.SameJson(ClientTest.Element(
            """{"name":"Мой Z.ai","harness":"claude","kind":"apiKey","provider":"zai","apiKey":"sk-zai-secret-0001","baseUrl":"https://api.z.ai/api/anthropic"}"""), createParams));
        Assert.Equal(("acc_7f3a9c2d1e4b", AccountProvider.Zai, true, "Мой Z.ai"), (created.Account.Id, created.Account.Provider, created.Account.HasKey, created.Account.Name));
        Assert.Equal(new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc), created.Account.CreatedAt);

        var updated = await client.Accounts.UpdateAsync(new AccountsUpdateParams("acc_7f3a9c2d1e4b", Name: "Рабочий", ApiKey: "sk-new"), ClientTest.Ct);
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"accountId":"acc_7f3a9c2d1e4b","name":"Рабочий","apiKey":"sk-new"}"""),
            ClientTest.Params(supervisor.Request(Methods.AccountsUpdate))));
        Assert.Equal("Мой Z.ai", updated.Account.Name); // заглушка на update отвечает тем же аккаунтом — здесь проверяем только params и разбор

        await client.Accounts.DeleteAsync("acc_7f3a9c2d1e4b", ClientTest.Ct);
        Assert.Equal("""{"accountId":"acc_7f3a9c2d1e4b"}""", supervisor.Request(Methods.AccountsDelete).Params!.Value.GetRawText());
    }

    [Fact]
    public async Task Models_ПараметрыИРезультат_RefreshНаПроводе()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.AccountsModels, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element(
                """{"accountId":"acc_1","models":[{"id":"glm-4.6","displayName":"GLM-4.6"},{"id":"glm-4.5-air"}],"fetchedAt":"2026-12-26T10:00:00.123Z","fromCache":false}""")));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var models = await client.Accounts.ModelsAsync("acc_1", ct: ClientTest.Ct);
        var cached = await client.Accounts.ModelsAsync("acc_1", refresh: true, ct: ClientTest.Ct);

        Assert.Equal("glm-4.6", models.Models[0].Id);
        Assert.Equal("GLM-4.6", models.Models[0].DisplayName);
        Assert.Null(models.Models[1].DisplayName);
        Assert.Equal(2, models.Models.Length);
        Assert.Equal(new DateTime(2026, 12, 26, 10, 0, 0, 123, DateTimeKind.Utc), models.FetchedAt);
        Assert.False(cached.FromCache);
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"accountId":"acc_1","refresh":false}"""), ClientTest.Params(supervisor.Request(Methods.AccountsModels))));
        Assert.Equal(2, supervisor.Requests.Count(r => r.Method == Methods.AccountsModels));
    }

    [Fact]
    public async Task Defaults_Get_Set()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.DefaultsGet, r => RpcMessage.Success(r.Id!.Value, ClientTest.Element("""{"harness":"claude","accountId":"acc_1","model":"glm-4.6"}""")));
            s.On(Methods.DefaultsSet, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
        });
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var defaults = await client.Defaults.GetAsync("claude", ClientTest.Ct);

        Assert.Equal(new HarnessDefault("claude", "acc_1", "glm-4.6"), defaults);
        Assert.Equal("""{"harness":"claude"}""", supervisor.Request(Methods.DefaultsGet).Params!.Value.GetRawText());
        await client.Defaults.SetAsync(new HarnessDefault("claude", null, "glm-4.6"), ClientTest.Ct);
        Assert.True(ClientTest.SameJson(ClientTest.Element("""{"harness":"claude","model":"glm-4.6"}"""), ClientTest.Params(supervisor.Request(Methods.DefaultsSet))));
    }

    [Fact]
    public async Task ОшибкиПрокидываются_RpcException()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.AccountsDelete, r => RpcMessage.Failure(r.Id, new RpcError((int)RpcErrorCode.AccountNotFound, "account not found", ClientTest.Element("""{"accountId":"acc_nope"}""")))));
        await using var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ClientTest.Ct);

        var error = await Assert.ThrowsAsync<RpcException>(() => client.Accounts.DeleteAsync("acc_nope", ClientTest.Ct));

        Assert.Equal((int)RpcErrorCode.AccountNotFound, error.Code);
        Assert.True(error.Is(RpcErrorCode.AccountNotFound));
        Assert.Contains("acc_nope", error.Details!.Value.GetRawText());
    }
}
