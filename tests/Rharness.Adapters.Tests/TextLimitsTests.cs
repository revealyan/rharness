using Rharness.Adapters;

namespace Rharness.Adapters.Tests;

/// <summary>Лимиты канала: вывод инструмента 1 МБ с признаком усечения, хвост stderr 4 КБ.</summary>
public class TextLimitsTests
{
    [Fact]
    public void КороткаяСтрока_ОстаётсяКакЕсть_БезУсечения()
    {
        var text = "привет";
        var result = TextLimits.Truncate(text, 10, out var truncated);
        Assert.False(truncated);
        Assert.Same(text, result);
    }

    [Fact]
    public void ДлиннаяСтрока_РежетсяДоЛимита_СПризнакомУсечения()
    {
        var text = new string('x', 11);
        var result = TextLimits.Truncate(text, 10, out var truncated);
        Assert.True(truncated);
        Assert.Equal(10, result.Length);
    }

    [Fact]
    public void ЛимитВыводаИнструмента_ОдинМегабайт()
    {
        var result = TextLimits.Truncate(new string('y', TextLimits.MaxToolOutputChars + 1), TextLimits.MaxToolOutputChars, out var truncated);
        Assert.True(truncated);
        Assert.Equal(TextLimits.MaxToolOutputChars, result.Length);
    }

    [Fact]
    public void Хвост_ПоследниеСимволы()
    {
        Assert.Equal("bcdef", TextLimits.Tail("abcdef", 5));
        Assert.Equal("abc", TextLimits.Tail("abc", 5));
    }

    [Fact]
    public void ДописываниеВХвост_НеУдерживаетБольшеЛимита()
    {
        var tail = string.Empty;
        foreach (var chunk in new[] { "1111", "2222", "3333", "4444" })
        {
            tail = TextLimits.AppendToTail(tail, chunk, 10);
        }

        Assert.Equal(10, tail.Length);
        Assert.Equal("2233334444", tail);
    }
}
