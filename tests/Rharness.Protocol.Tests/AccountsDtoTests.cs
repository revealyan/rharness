using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>accounts/* — формы раздела 3 docs/protocol.md; enum — строки camelCase.</summary>
public class AccountsDtoTests
{
    [Fact]
    public void Params_КруговойПроход()
    {
        Json.RoundtripIsEquivalent("""{"harness":"claude"}""", ProtocolJson.Wire.AccountsDetectParams);
        Json.RoundtripIsEquivalent("""{"harness":"claude"}""", ProtocolJson.Wire.AccountsLoginParams);
        Json.RoundtripIsEquivalent("""{}""", ProtocolJson.Wire.AccountsListParams);
        Json.RoundtripIsEquivalent("""{"accountId":"claude:oauth"}""", ProtocolJson.Wire.AccountsValidateParams);
    }

    [Fact]
    public void AccountsValidateResult_КруговойПроход()
    {
        Json.RoundtripIsEquivalent("""{"status":"valid","checkedAt":"2026-12-21T14:00:00.123Z"}""", ProtocolJson.Wire.AccountsValidateResult);
        Json.RoundtripIsEquivalent("""{"status":"invalid","detail":"401 from API","checkedAt":"2026-12-21T14:00:00.000Z"}""", ProtocolJson.Wire.AccountsValidateResult);
    }

    [Fact]
    public void AccountsLoginResult_КруговойПроход() =>
        Json.RoundtripIsEquivalent("""{"loginId":"l_01"}""", ProtocolJson.Wire.AccountsLoginResult);

    [Fact]
    public void AccountInfo_КруговойПроход_ОбаВида()
    {
        // oauth из ~/.claude, без detail
        Json.RoundtripIsEquivalent(
            """{"id":"claude:oauth","harness":"claude","name":"Claude Code (oauth)","kind":"oauth","source":"config","status":"valid"}""",
            ProtocolJson.Wire.AccountInfo);

        // apiKey из env, с detail
        var apiKey = JsonSerializer.Deserialize(
            """{"id":"claude:apiKey","harness":"claude","name":"ANTHROPIC_API_KEY","kind":"apiKey","source":"env","status":"unknown","detail":"не проверялся"}""",
            ProtocolJson.Wire.AccountInfo)!;
        Assert.Equal(AccountKind.ApiKey, apiKey.Kind);
        Assert.Equal(AccountSource.Env, apiKey.Source);
        Assert.Equal(AccountStatus.Unknown, apiKey.Status);
        Assert.Equal("не проверялся", apiKey.Detail);
        Json.AssertEquivalent(
            """{"id":"claude:apiKey","harness":"claude","name":"ANTHROPIC_API_KEY","kind":"apiKey","source":"env","status":"unknown","detail":"не проверялся"}""",
            JsonSerializer.Serialize(apiKey, ProtocolJson.Wire.AccountInfo));
    }

    [Fact]
    public void AccountsResult_КруговойПроход()
    {
        Json.RoundtripIsEquivalent(
            """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (oauth)","kind":"oauth","source":"config","status":"valid"}]}""",
            ProtocolJson.Wire.AccountsResult);
        Json.RoundtripIsEquivalent("""{"accounts":[]}""", ProtocolJson.Wire.AccountsResult);
    }

    [Fact]
    public void LoginFinishedNotification_КруговойПроход_ТриИсхода()
    {
        Json.RoundtripIsEquivalent("""{"loginId":"l_01","harness":"claude","outcome":"loggedIn","accountId":"claude:oauth"}""", ProtocolJson.Wire.LoginFinishedNotification);
        Json.RoundtripIsEquivalent("""{"loginId":"l_01","harness":"claude","outcome":"cancelled"}""", ProtocolJson.Wire.LoginFinishedNotification);
        Json.RoundtripIsEquivalent("""{"loginId":"l_01","harness":"claude","outcome":"failed","detail":"browser not found"}""", ProtocolJson.Wire.LoginFinishedNotification);
    }

    [Fact]
    public void НеизвестноеЗначениеEnum_НеЧитается()
    {
        // значения вне контракта — нарушение, получитель отвечает -32602 через исключение
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize("""{"kind":"unknownKind"}""", ProtocolJson.Wire.AccountInfo));
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize("""{"outcome":"oauth2"}""", ProtocolJson.Wire.LoginFinishedNotification));
    }
}
