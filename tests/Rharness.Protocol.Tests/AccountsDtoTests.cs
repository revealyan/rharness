using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>accounts/detect|list|validate|login — формы раздела 3 docs/protocol.md; enum — строки camelCase. R0.8a: kind native|apiKey, статус error.</summary>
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
        Json.RoundtripIsEquivalent("""{"status":"error","detail":"Нет связи с сервером","checkedAt":"2026-12-21T14:00:00.000Z"}""", ProtocolJson.Wire.AccountsValidateResult);
    }

    [Fact]
    public void AccountsLoginResult_КруговойПроход() =>
        Json.RoundtripIsEquivalent("""{"loginId":"l_01"}""", ProtocolJson.Wire.AccountsLoginResult);

    [Fact]
    public void AccountInfo_Native_КруговойПроход_ПодтипВSource()
    {
        // OAuth из ~/.claude — source config, без detail
        Json.RoundtripIsEquivalent(
            """{"id":"claude:oauth","harness":"claude","name":"Claude Code (native)","kind":"native","status":"valid","source":"config"}""",
            ProtocolJson.Wire.AccountInfo);

        // ключ из env — source env, с detail
        var key = JsonSerializer.Deserialize(
            """{"id":"claude:apiKey","harness":"claude","name":"ANTHROPIC_API_KEY","kind":"native","status":"unknown","source":"env","detail":"не проверялся"}""",
            ProtocolJson.Wire.AccountInfo)!;
        Assert.Equal(AccountKind.Native, key.Kind);
        Assert.Equal(AccountSource.Env, key.Source);
        Assert.Equal(AccountStatus.Unknown, key.Status);
        Assert.Equal("не проверялся", key.Detail);
        Assert.Null(key.Provider);
        Assert.Null(key.HasKey); // поля apiKey-аккаунта на проводе для native отсутствуют
        Json.AssertEquivalent(
            """{"id":"claude:apiKey","harness":"claude","name":"ANTHROPIC_API_KEY","kind":"native","status":"unknown","source":"env","detail":"не проверялся"}""",
            JsonSerializer.Serialize(key, ProtocolJson.Wire.AccountInfo));
    }

    [Fact]
    public void AccountInfo_ApiKey_КруговойПроход_БезСекрета()
    {
        // именованный аккаунт по ключу (R0.8a): провайдер, baseUrl, hasKey; источника и секрета нет
        Json.RoundtripIsEquivalent(
            """{"id":"acc_7f3a9c2d1e4b","harness":"claude","name":"Мой Z.ai","kind":"apiKey","status":"invalid","provider":"zai","baseUrl":"https://api.z.ai/api/anthropic","hasKey":true,"createdAt":"2026-12-26T10:00:00.000Z","lastValidatedAt":"2026-12-26T10:05:00.000Z","lastError":"Ключ отклонён (HTTP 401).","detail":"Ключ отклонён (HTTP 401)."}""",
            ProtocolJson.Wire.AccountInfo);

        var created = JsonSerializer.Deserialize(
            """{"id":"acc_1","harness":"claude","name":"OpenAI","kind":"apiKey","status":"unknown","provider":"openai","hasKey":true,"createdAt":"2026-12-26T10:00:00.000Z"}""",
            ProtocolJson.Wire.AccountInfo)!;
        Assert.Equal(AccountKind.ApiKey, created.Kind);
        Assert.Equal(AccountProvider.Openai, created.Provider);
        Assert.Null(created.Source);
        Assert.Null(created.BaseUrl); // стандартный для провайдера
        Assert.True(created.HasKey);
        Assert.DoesNotContain("apiKey\":", JsonSerializer.Serialize(created, ProtocolJson.Wire.AccountInfo), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AccountsResult_КруговойПроход()
    {
        Json.RoundtripIsEquivalent(
            """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code","kind":"native","status":"valid","source":"config"}]}""",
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
        // значения вне контракта — нарушение, получатель отвечает -32602 через исключение
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize("""{"kind":"unknownKind"}""", ProtocolJson.Wire.AccountInfo));
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize("""{"kind":"oauth"}""", ProtocolJson.Wire.AccountInfo)); // oauth ушёл в source
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize("""{"outcome":"oauth2"}""", ProtocolJson.Wire.LoginFinishedNotification));
    }
}
