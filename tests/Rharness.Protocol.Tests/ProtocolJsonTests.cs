using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>Контекст ProtocolJson.Wire: настройки канала, которые атрибут source-gen не выражает, и запрет отражения.</summary>
public class ProtocolJsonTests
{
    [Fact]
    public void Настройки_КакВАтрибутеПлюсКодировщикИEnum()
    {
        var options = ProtocolJson.Wire.Options;
        Assert.Same(JsonNamingPolicy.CamelCase, options.PropertyNamingPolicy);
        Assert.Equal(JsonIgnoreCondition.WhenWritingNull, options.DefaultIgnoreCondition);
        Assert.Same(JavaScriptEncoder.UnsafeRelaxedJsonEscaping, options.Encoder);
    }

    [Fact]
    public void Кириллица_НаПроводеЧитаемая()
    {
        var json = JsonSerializer.Serialize(new SessionSendMessageParams("s_7f3a", "Привет, мир"), ProtocolJson.Wire.SessionSendMessageParams);
        Assert.Contains("Привет, мир", json);
        Assert.DoesNotContain("\\u", json);

        // сгенерированный Default хорош во всём, кроме кодировщика — фиксируем разницу, чтобы она не удивила
        var escaped = JsonSerializer.Serialize(new SessionSendMessageParams("s_7f3a", "Привет, мир"), ProtocolJson.Default.SessionSendMessageParams);
        Assert.Contains("\\u041F", escaped);
    }

    [Theory]
    [InlineData(typeof(PermissionMode), PermissionMode.Default, "default")]
    [InlineData(typeof(PermissionMode), PermissionMode.AcceptEdits, "acceptEdits")]
    [InlineData(typeof(PermissionMode), PermissionMode.BypassPermissions, "bypassPermissions")]
    [InlineData(typeof(AccountKind), AccountKind.Native, "native")]
    [InlineData(typeof(AccountKind), AccountKind.ApiKey, "apiKey")]
    [InlineData(typeof(AccountProvider), AccountProvider.Anthropic, "anthropic")]
    [InlineData(typeof(AccountProvider), AccountProvider.Zai, "zai")]
    [InlineData(typeof(AccountProvider), AccountProvider.Openai, "openai")]
    [InlineData(typeof(AccountStatus), AccountStatus.Error, "error")]
    [InlineData(typeof(LoginOutcome), LoginOutcome.LoggedIn, "loggedIn")]
    [InlineData(typeof(HarnessState), HarnessState.NotInstalled, "notInstalled")]
    [InlineData(typeof(SessionEndReason), SessionEndReason.ProcessExited, "processExited")]
    [InlineData(typeof(ApprovalDecision), ApprovalDecision.AllowForSession, "allowForSession")]
    public void Enum_СтрокиCamelCase_ВместеСАкронимами(Type enumType, object value, string wire)
    {
        var typeInfo = ProtocolJson.Wire.GetTypeInfo(enumType)!;
        var json = JsonSerializer.Serialize(wire, ProtocolJson.Wire.String);
        Assert.Equal(json, JsonSerializer.Serialize(value, typeInfo));
        Assert.Equal(value, JsonSerializer.Deserialize(json, typeInfo));
    }

    [Fact]
    public void Время_ФиксированныеМиллисекунды_ИUtc()
    {
        var at = new DateTime(2026, 12, 21, 14, 0, 8, 500, DateTimeKind.Utc);
        Assert.Contains("\"at\":\"2026-12-21T14:00:08.500Z\"", Serialize(at));
        Assert.Contains("\"at\":\"2026-12-21T14:00:00.000Z\"", Serialize(at.AddMilliseconds(-8500)));

        // входящее с зоной читается и пишется уже в UTC; Local на выходе тоже приводится
        var offset = JsonSerializer.Deserialize("""{"sessionId":"s","seq":1,"at":"2026-12-21T17:00:00.000+03:00","durationMs":1}""", ProtocolJson.Wire.ThinkingEndEvent)!;
        Assert.Equal(DateTimeKind.Local, offset.At.Kind);
        Assert.Contains("\"at\":\"2026-12-21T14:00:00.000Z\"", Serialize(offset.At));
    }

    [Fact]
    public void ОтражениеВыключено_СериализацияБезTypeInfoПадает()
    {
        // флаг JsonSerializerIsReflectionEnabledByDefault=false из Directory.Build.props действует и в тестах:
        // всё идёт только через ProtocolJson
        Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(new EmptyResult()));
        Assert.Throws<InvalidOperationException>(() => JsonSerializer.Deserialize<EmptyResult>("""{}"""));
    }

    private static string Serialize(DateTime at) =>
        JsonSerializer.Serialize(new ThinkingEndEvent("s", 1, at, 1), ProtocolJson.Wire.ThinkingEndEvent);
}
