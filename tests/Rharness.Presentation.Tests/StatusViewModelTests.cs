using Rharness.Presentation.Notifications;
using Rharness.Presentation.Session;
using Rharness.Presentation.Status;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// R0.4b: статус-бар (features 1.23–1.25) и общий тост (5.4). Подключение «локаль · child|standalone», лимиты аккаунта из
/// <c>accounts/usage</c> (после <see cref="StatusViewModel.AttachAccount"/>), автокомпакт 80 %, контекст из usage; заметка
/// «контекст сжат 25k → 2k» после <c>compactBoundary</c> гаснет через 10 с, новая заменяет старую. Тост: показ, крестик,
/// автозакрытие, следующий заменяет предыдущий (таймер старого не гасит новый).
/// </summary>
public class StatusViewModelTests
{
    private static string ZaiUsage() =>
        $$"""{"accountId":"acc_1","fiveHour":{"usedPct":43.9,"resetsAt":"{{DateTime.UtcNow.AddHours(2):yyyy-MM-ddTHH:mm:ss.fffZ}}","utilization":43},"weekly":{"usedPct":28.8,"resetsAt":"{{DateTime.UtcNow.AddDays(5):yyyy-MM-ddTHH:mm:ss.fffZ}}"},"source":"zai","fetchedAt":"2026-12-26T09:46:00.672Z"}""";

    [Fact]
    public void Статус_ПодключениеАвтокомпактКонтекст_ИзUsage()
    {
        var usage = new UsageViewModel();
        var child = new StatusViewModel(usage, SupervisorMode.Child);
        var standalone = new StatusViewModel(usage, SupervisorMode.Standalone);
        Assert.Equal("локаль · child", child.ConnectionText);
        Assert.Equal("локаль · standalone", standalone.ConnectionText);
        Assert.Equal("лимиты: —", child.LimitsText); // аккаунта нет
        Assert.Equal("автокомпакт 80 %", child.AutoCompactText);
        Assert.Equal("контекст: —", child.ContextText);
        Assert.False(child.HasCompactNotice);

        usage.Apply(new UsageEvent("s_1", 1, DateTime.UtcNow, 1200, 340, null, null, 19540, 200000));
        Assert.Equal("контекст 10%", child.ContextText); // 19 540 / 200 000

        usage.Apply(new UsageEvent("s_1", 2, DateTime.UtcNow, 0, 0, null, null, 0, 1000000)); // прерванный ход: usage с нулями
        Assert.Equal("контекст 10%", child.ContextText); // контекст остался последний известный (находка живой проверки)
        Assert.Equal(0, usage.OutputTokens); // расход самого хода — как пришло (итог хода «0 вх / 0 исх»)
        usage.Apply(new UsageEvent("s_1", 3, DateTime.UtcNow, 800, 100, null, null, 50000, 200000));
        Assert.Equal("контекст 25%", child.ContextText); // настоящий usage снова обновляет
    }

    [Fact]
    public async Task Статус_Компакция_ЗаметкаНаДесятьСекунд_НоваяЗаменяетСтарую()
    {
        var gates = new Queue<TaskCompletionSource>();
        var usage = new UsageViewModel();
        var status = new StatusViewModel(usage, SupervisorMode.Child, delay: _ =>
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            gates.Enqueue(gate);
            return gate.Task;
        });

        status.OnCompacted(25421, 1891);
        Assert.Equal("контекст сжат 25k → 2k", status.CompactNotice);
        Assert.True(status.HasCompactNotice);
        status.OnCompacted(12000, null); // postTokens не пришёл
        Assert.Equal("контекст сжат 12k → —", status.CompactNotice);

        gates.Dequeue().SetResult(); // таймер первой заметки кончился — она устарела, не гасит новую
        await PresentationTest.UntilAsync(() => gates.Count == 1 || !status.HasCompactNotice);
        Assert.Equal("контекст сжат 12k → —", status.CompactNotice);
        gates.Dequeue().SetResult();
        await PresentationTest.UntilAsync(() => !status.HasCompactNotice);
        Assert.Null(status.CompactNotice);
        Assert.Equal(StatusViewModel.CompactNoticeDuration, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Статус_ЛимитыАккаунта_ПослеПодключения_ИБезАккаунтаНеСпрашивает()
    {
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.Initialize, request => RpcMessage.Success(request.Id!.Value, PresentationTest.Element(FakeSupervisor.HandshakeR08))); // с accounts.usage
            s.On(Methods.AccountsUsage, ZaiUsage());
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var usage = new UsageViewModel();
        var status = new StatusViewModel(usage, SupervisorMode.Child);
        status.AttachAccount(null, app.Client!);
        Assert.Equal(0, supervisor.Count(Methods.AccountsUsage)); // без аккаунта — не спрашиваем

        status.AttachAccount("acc_1", app.Client!);
        Assert.NotNull(status.Limits);
        await PresentationTest.UntilAsync(() => status.Limits!.HasWindows);
        Assert.Equal("5 часов 44% · неделя 29%", status.LimitsText);
        Assert.Equal("acc_1", PresentationTest.Params(supervisor.Request(Methods.AccountsUsage), ProtocolJson.Wire.AccountsUsageParams).AccountId);
    }

    [Fact]
    public async Task Тост_ПоказКрестикАвтозакрытие_СледующийЗаменяетПредыдущий()
    {
        var gates = new Queue<TaskCompletionSource>();
        var toast = new ToastViewModel(delay: _ =>
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            gates.Enqueue(gate);
            return gate.Task;
        });
        Assert.False(toast.IsVisible);
        Assert.False(toast.DismissCommand.CanExecute);

        toast.Show(ToastTexts.MessageReturned);
        Assert.Equal((ToastTexts.MessageReturned, true, true), (toast.Text, toast.IsVisible, toast.DismissCommand.CanExecute));
        toast.Show(ToastTexts.ImportTruncated); // следующий заменил предыдущий
        Assert.Equal(ToastTexts.ImportTruncated, toast.Text);

        gates.Dequeue().SetResult(); // таймер первого: текст уже другой — не гасит
        await PresentationTest.UntilAsync(() => gates.Count == 1);
        Assert.True(toast.IsVisible);
        gates.Dequeue().SetResult();
        await PresentationTest.UntilAsync(() => !toast.IsVisible);
        Assert.Null(toast.Text);

        toast.Show("ещё");
        await toast.DismissCommand.ExecuteAsync(); // крестик
        Assert.False(toast.IsVisible);
        gates.Dequeue().SetResult(); // таймер погашенного — безвреден
        Assert.False(toast.IsVisible);
        Assert.Equal(TimeSpan.FromSeconds(6), ToastViewModel.Duration);
    }
}
