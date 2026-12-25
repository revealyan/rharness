using System.Windows.Input;

namespace Rharness.Presentation.Tests;

/// <summary>Команда: условие доступности, защита от повторного входа, ошибка не пробрасывается, BCL ICommand для биндинга.</summary>
public class RharnessCommandTests
{
    [Fact]
    public void CanExecute_ПоУсловию_ИзменениеЧерезRaiseCanExecuteChanged()
    {
        var allowed = false;
        var command = new RharnessCommand(() => Task.CompletedTask, () => allowed);
        var changes = 0;
        command.CanExecuteChanged += (_, _) => changes++;
        Assert.False(command.CanExecute);
        allowed = true;
        command.RaiseCanExecuteChanged();
        Assert.True(command.CanExecute);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task ПокаВыполняется_CanExecuteFalse_ЗатемСноваTrue()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var command = new RharnessCommand(() => gate.Task);
        var running = command.ExecuteAsync();
        Assert.True(command.IsRunning);
        Assert.False(command.CanExecute);
        await command.ExecuteAsync(); // второй запуск — ничего не делает
        gate.SetResult();
        await running.WaitAsync(PresentationTest.Timeout, PresentationTest.Ct);
        Assert.False(command.IsRunning);
        Assert.True(command.CanExecute);
        Assert.Null(command.LastError);
    }

    [Fact]
    public async Task Ошибка_ВLastErrorИFailed_НеПробрасывается()
    {
        Exception? reported = null;
        var command = new RharnessCommand(() => throw new InvalidOperationException("boom"));
        command.Failed += error => reported = error;

        await command.ExecuteAsync();

        Assert.Equal("boom", command.LastError!.Message);
        Assert.Same(command.LastError, reported);
        Assert.True(command.CanExecute);
    }

    [Fact]
    public async Task ICommand_ВыполняетсяБезОжидания()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ICommand command = new RharnessCommand(() => gate.Task);
        Assert.True(command.CanExecute(null));
        command.Execute(null); // синхронный вход из биндинга — не ждёт
        Assert.False(command.CanExecute(null));
        gate.SetResult();
        await PresentationTest.UntilAsync(() => command.CanExecute(null));
    }

    /// <summary>Баг-лист 1: завершение команды приходит из пула — CanExecuteChanged и сброс IsRunning только через IUiDispatcher.</summary>
    [Fact]
    public async Task Завершение_CanExecuteChangedТолькоЧерезДиспетчер()
    {
        var dispatcher = new QueuedDispatcher();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var command = new RharnessCommand(() => gate.Task, dispatcher: dispatcher);
        var changes = 0;
        command.CanExecuteChanged += (_, _) => changes++;

        var running = command.ExecuteAsync();
        Assert.Equal(1, changes); // старт — сразу, в потоке вызывающего (кнопка гаснет без задержки)
        gate.SetResult();
        await running.WaitAsync(PresentationTest.Timeout, PresentationTest.Ct);
        Assert.Equal(1, changes); // работа закончилась в пуле — UI-поток ещё ничего не знает
        Assert.True(command.IsRunning);
        Assert.False(command.CanExecute);

        dispatcher.Drain();
        Assert.Equal(2, changes);
        Assert.False(command.IsRunning);
        Assert.True(command.CanExecute);
    }
}

/// <summary>Строки для UI: множественное число, длительности, размеры, проценты, токены.</summary>
public class FormattingTests
{
    [Theory]
    [InlineData(1, "шаг")]
    [InlineData(2, "шага")]
    [InlineData(5, "шагов")]
    [InlineData(11, "шагов")]
    [InlineData(14, "шагов")]
    [InlineData(21, "шаг")]
    [InlineData(22, "шага")]
    public void МножественноеЧисло(int count, string word) => Assert.Equal($"{count} {word}", Formatting.Count(count, "шаг", "шага", "шагов"));

    [Theory]
    [InlineData(500, "500 мс")]
    [InlineData(8000, "8 с")]
    [InlineData(80000, "1 мин 20 с")]
    [InlineData(120000, "2 мин")]
    [InlineData(3900000, "1 ч 5 мин")]
    public void Длительность(int milliseconds, string expected) => Assert.Equal(expected, Formatting.Duration(milliseconds));

    [Fact]
    public void РазмерыПроцентыТокеныВремя()
    {
        Assert.Equal(("512 Б", "121 КБ", "1,5 МБ", ""), (Formatting.Bytes(512), Formatting.Bytes(123456), Formatting.Bytes(1_572_864), Formatting.Bytes(null)));
        Assert.Equal(("10%", "100%", ""), (Formatting.Percent(0.0977), Formatting.Percent(1.5), Formatting.Percent(null)));
        Assert.Equal("340", Formatting.Tokens(340));
        Assert.Contains("200", Formatting.Tokens(1200));
        Assert.Equal("14:00", Formatting.Time(new DateTime(2026, 12, 21, 14, 0, 0, DateTimeKind.Local)));
    }
}
