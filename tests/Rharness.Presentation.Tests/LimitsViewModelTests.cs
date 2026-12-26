using Rharness.Presentation.Status;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>R0.8d: виджет лимитов (features 1.24) — запрос <c>accounts/usage</c>, тексты окон и источника, ошибка провайдера и канала, подписка <c>usageChanged</c> по аккаунту.</summary>
public class LimitsViewModelTests
{
    /// <summary>Сброс 5-часового окна — через 2 часа от сейчас (иначе текст «через …» к определённому часу станет «сброс сейчас»).</summary>
    private static string ZaiUsage() =>
        $$"""{"accountId":"acc_1","fiveHour":{"usedPct":43.9,"resetsAt":"{{DateTime.UtcNow.AddHours(2):yyyy-MM-ddTHH:mm:ss.fffZ}}","utilization":43},"weekly":{"usedPct":28.8,"resetsAt":"{{DateTime.UtcNow.AddDays(5):yyyy-MM-ddTHH:mm:ss.fffZ}}"},"source":"zai","fetchedAt":"2026-12-26T09:46:00.672Z"}""";

    [Fact]
    public async Task Лимиты_Запрос_ОкнаИсточник_Тексты()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.AccountsUsage, ZaiUsage()));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var limits = new LimitsViewModel("acc_1");
        Assert.Equal("—", limits.SummaryText);
        Assert.False(limits.HasWindows);

        await limits.RefreshAsync(app.Client!);

        var parms = PresentationTest.Params(supervisor.Request(Methods.AccountsUsage), ProtocolJson.Wire.AccountsUsageParams);
        Assert.Equal(("acc_1", false), (parms.AccountId, parms.Refresh));
        Assert.Equal(("44%", "29%"), (limits.FiveHour.UsedText, limits.Weekly.UsedText)); // проценты — целые
        Assert.Equal("Z.ai", limits.SourceText);
        Assert.True(limits.HasWindows);
        Assert.Equal("5 часов 44% · неделя 29%", limits.SummaryText);
        Assert.StartsWith("через ", limits.FiveHour.ResetsInText);
        Assert.StartsWith("сброс в ", limits.FiveHour.ResetsText);
        Assert.Null(limits.Error);
        Assert.False(limits.IsLoading);
    }

    [Fact]
    public async Task Лимиты_ОшибкаПровайдера_Текстом_ИОшибкаКанала()
    {
        await using var supervisor = new FakeSupervisor(s => s.On(Methods.AccountsUsage,
            """{"accountId":"acc_1","source":"oauth","error":"откройте Claude Code, чтобы обновить вход"}"""));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var limits = new LimitsViewModel("acc_1");
        await limits.RefreshAsync(app.Client!);
        Assert.False(limits.HasWindows);
        Assert.Equal("Claude подписка", limits.SourceText);
        Assert.Equal("откройте Claude Code, чтобы обновить вход", limits.SummaryText);

        supervisor.On(Methods.AccountsUsage, request => FakeSupervisor.Fail(request, -32007, "account not found", """{"accountId":"acc_1"}"""));
        await limits.RefreshAsync(app.Client!, refresh: true);
        Assert.True(PresentationTest.Params(supervisor.LastRequest(Methods.AccountsUsage), ProtocolJson.Wire.AccountsUsageParams).Refresh);
        Assert.Equal("Аккаунт не найден.", limits.Error);
    }

    [Fact]
    public async Task Лимиты_ПодпискаUsageChanged_ТолькоСвойАккаунт_DisposeОтписывает()
    {
        await using var supervisor = new FakeSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var limits = new LimitsViewModel("acc_1");
        var subscription = limits.Bind(app.Client!);

        supervisor.Notify(Methods.AccountsUsageChanged, """{"accountId":"acc_2","usage":{"accountId":"acc_2","fiveHour":{"usedPct":50},"source":"zai"}}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.False(limits.HasWindows); // чужой аккаунт

        supervisor.Notify(Methods.AccountsUsageChanged, """{"accountId":"acc_1","usage":{"accountId":"acc_1","fiveHour":{"usedPct":10},"weekly":{"usedPct":5},"source":"zai"}}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Equal("5 часов 10% · неделя 5%", limits.SummaryText);

        subscription.Dispose();
        supervisor.Notify(Methods.AccountsUsageChanged, """{"accountId":"acc_1","usage":{"accountId":"acc_1","fiveHour":{"usedPct":20},"source":"zai"}}""");
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Equal("10%", limits.FiveHour.UsedText); // после отписки — не обновилось
    }
}
