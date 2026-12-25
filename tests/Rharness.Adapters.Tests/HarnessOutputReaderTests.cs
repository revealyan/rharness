using System.Text.Json;
using Rharness.Adapters;

namespace Rharness.Adapters.Tests;

/// <summary>Читатель stdout харнеса: строка → JSON, битая строка не роняет поток, stderr копится в хвост.</summary>
public class HarnessOutputReaderTests
{
    [Fact]
    public async Task Строки_РазбираютсяВJson_ПустыеПропускаются()
    {
        var reader = new HarnessOutputReader(new StringReader("{\"type\":\"a\"}\n\n   \n{\"type\":\"b\"}\n"), TextReader.Null);
        var messages = await reader.ReadAsync().ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, messages.Count);
        using (messages[0])
        {
            Assert.True(messages[0].IsJson);
            Assert.Equal("a", messages[0].Json.String("type"));
        }

        using (messages[1])
        {
            Assert.Equal("b", messages[1].Json.String("type"));
        }
    }

    [Fact]
    public async Task БитаяСтрока_СообщениеСError_ПотокПродолжается()
    {
        var reader = new HarnessOutputReader(new StringReader("not json\n{\"type\":\"ok\"}\n[1,2]\n"), TextReader.Null);
        var messages = await reader.ReadAsync().ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(3, messages.Count);
        using (messages[0])
        {
            Assert.False(messages[0].IsJson);
            Assert.NotNull(messages[0].Error);
            Assert.Equal("not json", messages[0].Line);
            Assert.Equal(JsonValueKind.Undefined, messages[0].Json.ValueKind);
        }

        using (messages[1])
        {
            Assert.True(messages[1].IsJson);
        }

        using (messages[2])
        {
            Assert.False(messages[2].IsJson);
            Assert.Contains("не объект", messages[2].Error);
        }
    }

    [Fact]
    public async Task ПустойПоток_БезСообщений()
    {
        var reader = new HarnessOutputReader(new StringReader(string.Empty), TextReader.Null);
        Assert.Empty(await reader.ReadAsync().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Stderr_КопитсяВХвостПоследниеКилобайты()
    {
        var stderr = new string('x', 5000) + "end";
        var reader = new HarnessOutputReader(new StringReader("{\"type\":\"a\"}\n"), new StringReader(stderr));
        await reader.ReadAsync().ToListAsync(TestContext.Current.CancellationToken);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!reader.StderrTail.EndsWith("end", StringComparison.Ordinal) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.Equal(TextLimits.StderrTailChars, reader.StderrTail.Length);
        Assert.EndsWith("end", reader.StderrTail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Отмена_ОстанавливаетЧтение()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.Cancel();
        var reader = new HarnessOutputReader(new StringReader("{\"type\":\"a\"}\n"), TextReader.Null, cts.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadAsync().ToListAsync(TestContext.Current.CancellationToken).AsTask());
    }
}
