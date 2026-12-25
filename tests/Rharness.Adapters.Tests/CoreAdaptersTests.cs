using System.Text.Json;
using Rharness.Adapters;
using Rharness.Protocol;

namespace Rharness.Adapters.Tests;

/// <summary>Ядро адаптеров: имена capabilities, нумерация событий под нагрузкой, чтение сырого JSON, сборка JSON без отражения.</summary>
public class CoreAdaptersTests
{
    [Fact]
    public void Capabilities_ИменаВПорядкеТаблицыРаздела4()
    {
        Assert.Equal(["thinking", "usage", "fileEdit", "command", "approval", "interrupt"], new Capabilities(true, true, true, true, true, true).Names());
        Assert.Empty(Capabilities.None.Names());
        Assert.Equal(["command"], new Capabilities(Command: true).Names());
    }

    [Fact]
    public void EventSequence_СПервогоБезПропусков_ИзРазныхПотоков()
    {
        var received = new List<SessionEvent>();
        var sequence = new EventSequence("s_1", received.Add);
        Parallel.For(0, 100, i => sequence.Next((seq, at) => new TextDeltaEvent("s_1", seq, at, i.ToString())));

        Assert.Equal(Enumerable.Range(1, 100).Select(i => (long)i), received.Select(e => e.Seq));
        Assert.All(received, e => Assert.Equal("s_1", e.SessionId));
        Assert.All(received, e => Assert.Equal(DateTimeKind.Utc, e.At.Kind));
    }

    [Fact]
    public void JsonProps_ОтсутствиеИNull_ДаютПусто()
    {
        using var doc = JsonDocument.Parse("""{"a":"x","b":null,"c":{"d":1},"e":[1,2],"f":[],"g":true}""");
        var root = doc.RootElement;
        Assert.Equal("x", root.String("a"));
        Assert.Null(root.String("b"));
        Assert.Null(root.String("missing"));
        Assert.Null(root.String("c"));
        Assert.Null(root.Int("a"));
        Assert.Equal(1, root.Get("c")!.Value.Int("d"));
        Assert.Equal(2, root.Items("e").Count());
        Assert.Empty(root.Items("f"));
        Assert.Empty(root.Items("a"));
        Assert.True(root.Bool("g"));
        Assert.Null(root.Bool("a"));
        Assert.Null(default(JsonElement).String("a"));
        Assert.Null(default(JsonElement).Get("a"));
    }

    [Fact]
    public void ContentText_СтрокаИлиСклейкаТекстовыхБлоков()
    {
        using var blocks = JsonDocument.Parse("""[{"type":"text","text":"a"},{"type":"image"},{"type":"text","text":"b"}]""");
        using var empty = JsonDocument.Parse("[]");
        using var str = JsonDocument.Parse("\"hi\"");
        Assert.Equal("hi", str.RootElement.ContentText());
        Assert.Equal("a\nb", blocks.RootElement.ContentText());
        Assert.Equal(string.Empty, empty.RootElement.ContentText());
        Assert.Equal(string.Empty, default(JsonElement).ContentText());
    }

    [Fact]
    public void HarnessJson_КириллицаЧитаемая_ИСырыеЭлементы()
    {
        using var doc = JsonDocument.Parse("""{"command":"ls -la"}""");
        var json = HarnessJson.Build(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("type", "пользователь");
            writer.WriteRaw("input", doc.RootElement);
            writer.WriteRaw("missing", default);
            writer.WriteEndObject();
        });
        Assert.Equal("""{"type":"пользователь","input":{"command":"ls -la"},"missing":null}""", json);
    }
}
