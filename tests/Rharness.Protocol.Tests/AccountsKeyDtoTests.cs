using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>R0.8a: accounts/create|update|delete|models и defaults/get|set — формы docs/protocol.md, раздел 3; секрет — только в params.</summary>
public class AccountsKeyDtoTests
{
    [Fact]
    public void Create_Params_КруговойПроход()
    {
        Json.RoundtripIsEquivalent(
            """{"name":"Мой Z.ai","harness":"claude","kind":"apiKey","provider":"zai","apiKey":"sk-zai-secret-0001","baseUrl":"https://api.z.ai/api/anthropic"}""",
            ProtocolJson.Wire.AccountsCreateParams);
        Json.RoundtripIsEquivalent(
            """{"name":"Claude","harness":"claude","kind":"native"}""",
            ProtocolJson.Wire.AccountsCreateParams);
    }

    [Fact]
    public void Update_Delete_Params_КруговойПроход()
    {
        Json.RoundtripIsEquivalent("""{"accountId":"acc_1","name":"Рабочий"}""", ProtocolJson.Wire.AccountsUpdateParams);
        Json.RoundtripIsEquivalent("""{"accountId":"acc_1","baseUrl":""}""", ProtocolJson.Wire.AccountsUpdateParams); // пустая строка = сброс на стандартный
        Json.RoundtripIsEquivalent("""{"accountId":"acc_1","apiKey":"sk-new"}""", ProtocolJson.Wire.AccountsUpdateParams);
        Json.RoundtripIsEquivalent("""{"accountId":"acc_1"}""", ProtocolJson.Wire.AccountsDeleteParams);
    }

    [Fact]
    public void Models_ParamsИResult_КруговойПроход()
    {
        Json.RoundtripIsEquivalent("""{"accountId":"acc_1","refresh":false}""", ProtocolJson.Wire.AccountsModelsParams); // bool false пишется
        Json.RoundtripIsEquivalent("""{"accountId":"acc_1","refresh":true}""", ProtocolJson.Wire.AccountsModelsParams);
        Json.RoundtripIsEquivalent(
            """{"accountId":"acc_1","models":[{"id":"glm-4.6","displayName":"GLM-4.6"},{"id":"glm-4.5-air"}],"fetchedAt":"2026-12-26T10:00:00.123Z","fromCache":false}""",
            ProtocolJson.Wire.AccountsModelsResult);
    }

    [Fact]
    public void AccountResult_СодержитТотЖеAccountInfo()
    {
        Json.RoundtripIsEquivalent(
            """{"account":{"id":"acc_1","harness":"claude","name":"OpenAI","kind":"apiKey","status":"unknown","provider":"openai","hasKey":true,"createdAt":"2026-12-26T10:00:00.000Z"}}""",
            ProtocolJson.Wire.AccountResult);
    }

    [Fact]
    public void Defaults_ParamsИResult_КруговойПроход()
    {
        Json.RoundtripIsEquivalent("""{"harness":"claude"}""", ProtocolJson.Wire.DefaultsGetParams);
        Json.RoundtripIsEquivalent("""{"harness":"claude","accountId":"acc_1","model":"glm-4.6"}""", ProtocolJson.Wire.HarnessDefault);
        Json.RoundtripIsEquivalent("""{"harness":"claude"}""", ProtocolJson.Wire.HarnessDefault); // база не задана
        Json.RoundtripIsEquivalent("""{"harness":"claude","accountId":"acc_1"}""", ProtocolJson.Wire.DefaultsSetParams); // model null — сбросить модель, на проводе отсутствует
    }

    [Fact]
    public void SessionStart_AccountIdНеобязателен()
    {
        Json.RoundtripIsEquivalent("""{"harness":"claude","projectPath":"C:\\\\work\\\\app"}""", ProtocolJson.Wire.SessionStartParams);
        var parms = JsonSerializer.Deserialize("""{"harness":"claude","projectPath":"C:\\work\\app"}""", ProtocolJson.Wire.SessionStartParams)!;
        Assert.Null(parms.AccountId);
        Assert.Null(parms.Model);
    }
}
