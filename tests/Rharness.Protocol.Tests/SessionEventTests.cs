using System.Text.Json;
using Rharness.Protocol;
using Xunit;

namespace Rharness.Protocol.Tests;

/// <summary>
/// Модель событий session/event — по примеру на kind из раздела 4 docs/protocol.md. Читается как абстрактный
/// <see cref="SessionEvent"/>, union подбирает наследника по <c>kind</c> (на проводе он первым — см. SessionEvent).
/// </summary>
public class SessionEventTests
{
    public static IEnumerable<object[]> Examples()
    {
        yield return [typeof(UserMessageEvent), Kinds.UserMessage, """{"kind":"userMessage","sessionId":"s_7f3a","seq":11,"at":"2026-12-21T14:00:00.000Z","text":"Привет, покажи тесты"}"""];
        yield return [typeof(TextDeltaEvent), Kinds.TextDelta, """{"kind":"textDelta","sessionId":"s_7f3a","seq":12,"at":"2026-12-21T14:00:00.123Z","text":"Привет, "}"""];
        yield return [typeof(ThinkingDeltaEvent), Kinds.ThinkingDelta, """{"kind":"thinkingDelta","sessionId":"s_7f3a","seq":13,"at":"2026-12-21T14:00:00.456Z","text":"Сначала посмотрю на тесты…"}"""];
        yield return [typeof(ThinkingEndEvent), Kinds.ThinkingEnd, """{"kind":"thinkingEnd","sessionId":"s_7f3a","seq":14,"at":"2026-12-21T14:00:08.456Z","durationMs":8000}"""];
        yield return [typeof(ToolStartEvent), Kinds.ToolStart, """{"kind":"toolStart","sessionId":"s_7f3a","seq":15,"at":"2026-12-21T14:00:08.500Z","toolCallId":"tc_1","name":"Read","input":{"file_path":"C:\\work\\app\\Program.cs"}}"""];
        yield return [typeof(ToolEndEvent), Kinds.ToolEnd, """{"kind":"toolEnd","sessionId":"s_7f3a","seq":16,"at":"2026-12-21T14:00:08.700Z","toolCallId":"tc_1","output":"…содержимое файла…","isError":false,"durationMs":200}"""];
        yield return [typeof(FileEditEvent), Kinds.FileEdit, """{"kind":"fileEdit","sessionId":"s_7f3a","seq":17,"at":"2026-12-21T14:00:09.100Z","toolCallId":"tc_2","path":"src/App.cs","addLines":3,"delLines":1,"diff":"--- a/src/App.cs\n+++ b/src/App.cs\n@@ -10,1 +10,3 @@\n-old\n+new\n+more"}"""];
        yield return [typeof(CommandEvent), Kinds.Command, """{"kind":"command","sessionId":"s_7f3a","seq":18,"at":"2026-12-21T14:00:09.200Z","toolCallId":"tc_3","command":"dotnet test","cwd":"C:\\work\\app"}"""];
        yield return [typeof(ApprovalEvent), Kinds.Approval, """{"kind":"approval","sessionId":"s_7f3a","seq":19,"at":"2026-12-21T14:00:09.800Z","approvalId":"a_01","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","status":"pending"}"""];
        yield return [typeof(ApprovalEvent), Kinds.Approval, """{"kind":"approval","sessionId":"s_7f3a","seq":20,"at":"2026-12-21T14:00:31.000Z","approvalId":"a_01","tool":"Bash","input":{"command":"dotnet test"},"description":"Запустить команду: dotnet test","status":"resolved","decision":"allow"}"""];
        yield return [typeof(UsageEvent), Kinds.Usage, """{"kind":"usage","sessionId":"s_7f3a","seq":21,"at":"2026-12-21T14:00:40.000Z","inputTokens":1200,"outputTokens":340,"cacheReadTokens":18000,"cacheWriteTokens":0,"contextUsedTokens":19540,"contextWindowTokens":200000}"""];
        yield return [typeof(ErrorEvent), Kinds.Error, """{"kind":"error","sessionId":"s_7f3a","seq":22,"at":"2026-12-21T14:00:40.100Z","code":"rate_limit","message":"429 from API","recoverable":true}"""];
        yield return [typeof(TurnEndEvent), Kinds.TurnEnd, """{"kind":"turnEnd","sessionId":"s_7f3a","seq":23,"at":"2026-12-21T14:00:40.200Z","durationMs":32000,"stopReason":"endTurn"}"""];
        yield return [typeof(ProcessStateEvent), Kinds.ProcessState, """{"kind":"processState","sessionId":"s_7f3a","seq":24,"at":"2026-12-21T14:01:00.000Z","state":"exited","exitCode":1,"reason":"crash","stderrTail":"…последние 4 КБ stderr…"}"""];
        yield return [typeof(SessionEndEvent), Kinds.SessionEnd, """{"kind":"sessionEnd","sessionId":"s_7f3a","seq":25,"at":"2026-12-21T14:01:00.000Z","reason":"processExited"}"""];
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void Пример_ЧитаетсяНаследникомПоВиду_ИПишетсяЭквивалентно(Type expectedType, string expectedKind, string json)
    {
        var evt = JsonSerializer.Deserialize(json, ProtocolJson.Wire.SessionEvent)!;
        Assert.Equal(expectedType, evt.GetType());
        Assert.Equal(expectedKind, evt.Kind);
        Assert.Equal(expectedKind, evt switch
        {
            UserMessageEvent => Kinds.UserMessage,
            TextDeltaEvent => Kinds.TextDelta,
            ThinkingDeltaEvent => Kinds.ThinkingDelta,
            ThinkingEndEvent => Kinds.ThinkingEnd,
            ToolStartEvent => Kinds.ToolStart,
            ToolEndEvent => Kinds.ToolEnd,
            FileEditEvent => Kinds.FileEdit,
            CommandEvent => Kinds.Command,
            ApprovalEvent => Kinds.Approval,
            UsageEvent => Kinds.Usage,
            ErrorEvent => Kinds.Error,
            TurnEndEvent => Kinds.TurnEnd,
            ProcessStateEvent => Kinds.ProcessState,
            SessionEndEvent => Kinds.SessionEnd,
            _ => throw new InvalidOperationException("неизвестный наследник: " + evt.GetType()),
        });

        var again = JsonSerializer.Serialize(evt, ProtocolJson.Wire.SessionEvent);
        Assert.Equal(1, CountOccurrences(again, "\"kind\""));
        Json.AssertEquivalent(json, again);
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void Конверт_ОбщоДляВсехВидов(Type expectedType, string expectedKind, string json)
    {
        // в уведомлении событие лежит в params — путь супервизор → оболочка целиком
        var line = $$"""{"jsonrpc":"2.0","method":"session/event","params":{{json}}}""";
        var message = RpcFraming.Decode(line)!;
        Assert.Equal(Methods.SessionEvent, message.Method);
        var evt = JsonSerializer.Deserialize(message.Params!.Value, ProtocolJson.Wire.SessionEvent)!;
        Assert.Equal(expectedType, evt.GetType());
        Assert.Equal(expectedKind, evt.Kind);
        Assert.Equal("s_7f3a", evt.SessionId);
        Assert.Equal(DateTimeKind.Utc, evt.At.Kind);
        Assert.Equal(2026, evt.At.Year);
    }

    [Fact]
    public void ПоляНагрузки_ЧитаютсяСвоимиТипами()
    {
        var fileEdit = ReadAs<FileEditEvent>(Kinds.FileEdit);
        Assert.Equal(3, fileEdit.AddLines);
        Assert.Equal(1, fileEdit.DelLines);
        Assert.Contains("@@ -10,1 +10,3 @@", fileEdit.Diff);

        // второй пример approval — закрытый: decision заполнен, reason нет
        var approval = (ApprovalEvent)JsonSerializer.Deserialize(Examples().Where(e => (Type)e[0] == typeof(ApprovalEvent)).Skip(1).First()[2].ToString()!, ProtocolJson.Wire.SessionEvent)!;
        Assert.Equal(ApprovalStatus.Resolved, approval.Status);
        Assert.Equal(ApprovalDecision.Allow, approval.Decision);
        Assert.Null(approval.Reason);
        Assert.Equal("""{"command":"dotnet test"}""", approval.Input.GetRawText());

        var process = ReadAs<ProcessStateEvent>(Kinds.ProcessState);
        Assert.Equal(ProcessState.Exited, process.State);
        Assert.Equal(1, process.ExitCode);
        Assert.Null(process.Pid);

        Assert.Equal(StopReason.EndTurn, ReadAs<TurnEndEvent>(Kinds.TurnEnd).StopReason);
        Assert.Equal("Привет, покажи тесты", ReadAs<UserMessageEvent>(Kinds.UserMessage).Text);
        Assert.Equal(DateTimeKind.Utc, ReadAs<SessionEndEvent>(Kinds.SessionEnd).At.Kind);
        Assert.Equal(SessionEndReason.ProcessExited, ReadAs<SessionEndEvent>(Kinds.SessionEnd).Reason);
    }

    private static T ReadAs<T>(string kind)
        where T : SessionEvent =>
        (T)JsonSerializer.Deserialize(Examples().First(e => (string)e[1] == kind)[2].ToString()!, ProtocolJson.Wire.SessionEvent)!;

    [Fact]
    public void НеизвестныйKind_НеЧитается() =>
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize("""{"kind":"somethingNew","sessionId":"s","seq":1,"at":"2026-12-21T14:00:00Z"}""", ProtocolJson.Wire.SessionEvent));

    [Fact]
    public void ПятнадцатьПримеров_НаЧетырнадцатьВидов()
    {
        Assert.Equal(15, Examples().Count());
        Assert.Equal(14, Examples().Select(e => (string)e[1]).Distinct().Count());
    }

    private static int CountOccurrences(string text, string sub)
    {
        var count = 0;
        for (var i = text.IndexOf(sub, StringComparison.Ordinal); i >= 0; i = text.IndexOf(sub, i + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
