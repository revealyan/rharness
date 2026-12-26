using System.Text.Json;
using Rharness.Protocol;

namespace Rharness.Protocol.Tests;

/// <summary>
/// R0.4: вложения (features 1.17) — <c>Attachment</c> в <c>sendMessage</c>/<c>session/start</c> (данные base64 по каналу),
/// <c>AttachmentInfo</c> в <c>userMessage</c> (без данных), уведомление <c>session/userMessageReturned</c> (features 1.18),
/// лимиты <see cref="AttachmentLimits"/>. Форматы — docs/protocol.md, разделы 3–4.
/// </summary>
public class AttachmentDtoTests
{
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

    [Fact]
    public void SendMessage_СВложениями_Roundtrip_БезВложенийПолеНеПишется()
    {
        const string json =
            $$"""{"sessionId":"s_1","text":"Что на картинке?","attachments":[{"name":"shot.png","mime":"image/png","sizeBytes":68,"dataBase64":"{{Png}}","path":"docs/shot.png"},{"name":"notes.txt","mime":"text/plain","sizeBytes":12,"dataBase64":"0J/RgNC40LLQtdGCLAo="}]}""";

        Json.RoundtripIsEquivalent(json, ProtocolJson.Wire.SessionSendMessageParams);
        var parms = JsonSerializer.Deserialize(json, ProtocolJson.Wire.SessionSendMessageParams)!;
        Assert.Equal(("shot.png", "image/png", 68L, "docs/shot.png"), (parms.Attachments![0].Name, parms.Attachments[0].Mime, parms.Attachments[0].SizeBytes, parms.Attachments[0].Path));
        Assert.Null(parms.Attachments[1].Path);

        Json.RoundtripIsEquivalent("""{"sessionId":"s_1","text":"Привет"}""", ProtocolJson.Wire.SessionSendMessageParams);
        Assert.Null(JsonSerializer.Deserialize("""{"sessionId":"s_1","text":"Привет"}""", ProtocolJson.Wire.SessionSendMessageParams)!.Attachments);
    }

    [Fact]
    public void SessionStart_СВложениями_Roundtrip_СтарыйФорматЧитается()
    {
        const string json =
            $$"""{"harness":"claude","projectPath":"C:\\work\\app","accountId":"claude:oauth","prompt":"Опиши","attachments":[{"name":"a.png","mime":"image/png","sizeBytes":68,"dataBase64":"{{Png}}"}]}""";

        Json.RoundtripIsEquivalent(json, ProtocolJson.Wire.SessionStartParams);
        Assert.Null(JsonSerializer.Deserialize("""{"harness":"claude","projectPath":"C:\\work\\app","accountId":"claude:oauth"}""", ProtocolJson.Wire.SessionStartParams)!.Attachments);
    }

    [Fact]
    public void UserMessage_СВложениями_ТолькоСведения_БезВложенийКакРаньше()
    {
        const string with =
            """{"kind":"userMessage","sessionId":"s_1","seq":3,"at":"2026-12-26T10:00:00.000Z","text":"Что на картинке?","attachments":[{"name":"shot.png","mime":"image/png","sizeBytes":68,"path":"docs/shot.png"}]}""";

        var evt = Assert.IsType<UserMessageEvent>(JsonSerializer.Deserialize(with, ProtocolJson.Wire.SessionEvent));
        Assert.Equal(("shot.png", "image/png", 68L), (evt.Attachments![0].Name, evt.Attachments[0].Mime, evt.Attachments[0].SizeBytes));
        Json.AssertEquivalent(with, JsonSerializer.Serialize(evt, ProtocolJson.Wire.SessionEvent));

        const string without = """{"kind":"userMessage","sessionId":"s_1","seq":3,"at":"2026-12-26T10:00:00.000Z","text":"Привет"}""";
        Assert.Null(Assert.IsType<UserMessageEvent>(JsonSerializer.Deserialize(without, ProtocolJson.Wire.SessionEvent)).Attachments);
        Json.AssertEquivalent(without, JsonSerializer.Serialize(new UserMessageEvent("s_1", 3, new DateTime(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc), "Привет"), ProtocolJson.Wire.SessionEvent));
    }

    [Fact]
    public void UserMessageReturned_Уведомление_Roundtrip()
    {
        const string json =
            """{"sessionId":"s_1","text":"Опиши","attachments":[{"name":"a.png","mime":"image/png","sizeBytes":68}]}""";

        Json.RoundtripIsEquivalent(json, ProtocolJson.Wire.UserMessageReturnedNotification);
        Json.RoundtripIsEquivalent("""{"sessionId":"s_1","text":"Опиши"}""", ProtocolJson.Wire.UserMessageReturnedNotification);
        Assert.Equal("session/userMessageReturned", Methods.SessionUserMessageReturned);
    }

    [Fact]
    public void AttachmentInfo_From_БезДанных_ПустойСписокДаетNull()
    {
        var infos = AttachmentInfo.FromAll([new Attachment("a.png", "image/png", 5, Png, "x/a.png"), new Attachment("b.txt", "text/plain", 1, "YQ==")]);
        Assert.Equal(new[] { ("a.png", "image/png", 5L, "x/a.png"), ("b.txt", "text/plain", 1L, (string?)null) }, infos!.Select(i => (i.Name, i.Mime, i.SizeBytes, i.Path)).ToArray());
        Assert.Null(AttachmentInfo.FromAll(null));
        Assert.Null(AttachmentInfo.FromAll([]));
    }

    [Theory]
    [InlineData("YQ==", 1)]      // "a"
    [InlineData("YWI=", 2)]      // "ab"
    [InlineData("YWJj", 3)]      // "abc"
    [InlineData("AAAA", 3)]
    public void DecodedSize_КаноническийBase64(string base64, long expected) =>
        Assert.Equal(expected, AttachmentLimits.DecodedSize(base64));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Y")]            // не кратно 4
    [InlineData("YWJ")]          // без паддинга
    [InlineData("YQ=")]
    [InlineData("====")]         // только паддинг
    [InlineData("Y WJj")]        // пробел
    [InlineData("YWJj\n")]       // перевод строки
    [InlineData("YW*j")]         // посторонний символ
    [InlineData("=YWJ")]         // «=» не в конце
    public void DecodedSize_НеВалидно(string? base64) =>
        Assert.Null(AttachmentLimits.DecodedSize(base64));

    [Fact]
    public void Check_Лимиты_Файл10МБ_Сумма25МБ()
    {
        Assert.Equal(10L * 1024 * 1024, AttachmentLimits.MaxFileBytes);
        Assert.Equal(25L * 1024 * 1024, AttachmentLimits.MaxTotalBytes);
        var mb10 = new string('A', (int)(AttachmentLimits.MaxFileBytes / 3 + 1) * 4); // 10 МБ + 1 байт
        var mb9 = new string('A', (int)(9L * 1024 * 1024 / 3) * 4);

        Assert.Null(AttachmentLimits.Check(null, out var total0));
        Assert.Equal(0, total0);
        Assert.Null(AttachmentLimits.Check([new Attachment("a", "text/plain", 1, mb9)], out var total9));
        Assert.Equal(9L * 1024 * 1024 / 3 * 3, total9);
        Assert.Equal(AttachmentLimits.TooLarge, AttachmentLimits.Check([new Attachment("a", "text/plain", 1, mb10)], out _));
        Assert.Equal(AttachmentLimits.TooLarge, AttachmentLimits.Check(
            [new Attachment("a", "text/plain", 1, mb9), new Attachment("b", "text/plain", 1, mb9), new Attachment("c", "text/plain", 1, mb9)], out _));
        Assert.Null(AttachmentLimits.Check(
            [new Attachment("a", "text/plain", 1, mb9), new Attachment("b", "text/plain", 1, mb9)], out var total18));
        Assert.Equal(18L * 1024 * 1024, total18); // два по 9 МБ — в пределах 25; третий (строкой выше) выводит за 25
    }

    [Fact]
    public void Check_Структура_ИмяMimeДанные()
    {
        Assert.Equal(AttachmentLimits.Invalid, AttachmentLimits.Check([new Attachment("", "text/plain", 1, "YQ==")], out _));
        Assert.Equal(AttachmentLimits.Invalid, AttachmentLimits.Check([new Attachment("a", "", 1, "YQ==")], out _));
        Assert.Equal(AttachmentLimits.MissingData, AttachmentLimits.Check([new Attachment("a", "text/plain", 1)], out _));
        Assert.Equal(AttachmentLimits.MissingData, AttachmentLimits.Check([new Attachment("a", "text/plain", 1, "")], out _));
        Assert.Equal(AttachmentLimits.Invalid, AttachmentLimits.Check([new Attachment("a", "text/plain", 1, "не base64")], out _));
        Assert.Null(AttachmentLimits.Check([], out _));
    }
}
