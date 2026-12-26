using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>R0.8d: настройки · Супервизор — статус и журнал при открытии, «Завершить» с подтверждением; архив и хранение: статистика, чистка (dry run → подтверждение), экспорт, вакуум, очистка.</summary>
public partial class SettingsViewModelTests
{
    private const string OneClosedSession =
        """{"sessions":[{"sessionId":"s_1","harness":"claude","accountId":"acc_1","projectPath":"C:\\p","model":null,"state":"exited","pid":null,"lastEventAt":"2026-12-21T10:00:00.000Z","waitingForApproval":false,"createdAt":"2026-12-21T09:00:00.000Z","title":"План","endReason":"closed"}]}""";

    [Fact]
    public async Task Супервизор_СтатусЖурналИХранилище_ПриОткрытии()
    {
        await using var supervisor = R08Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Supervisor;
        Assert.Equal(1, supervisor.Count(Methods.SupervisorStatus));
        Assert.Equal(1, supervisor.Count(Methods.SupervisorLogsTail));
        Assert.Equal(1, supervisor.Count(Methods.StorageStats));
        Assert.Null(tab.Error);
        Assert.Equal(("child · stdio", "pid 4242", "0.3.1", "1 ч 2 мин", "1 живая сессия"), (tab.ModeText, tab.PidText, tab.VersionText, tab.UptimeText, tab.SessionsLiveText));
        Assert.Equal(@"C:\tmp\rh", tab.DataDir);
        Assert.False(tab.HasLogFile);
        Assert.Equal("[10:00:00] supervisor started" + Environment.NewLine + "[10:00:01] claude 2.1.354 ready", tab.LogText);
        Assert.False(tab.RestartCommand.CanExecute); // child-режим: перезапускает оболочка
        Assert.True(tab.BeginShutdownCommand.CanExecute);
        Assert.Equal(("512 КБ", "живых 1 · закрытых 3 · умерших 2", "1200 событий"), (tab.DbSizeText, tab.SessionsText, tab.EventsText));
        Assert.StartsWith("старейшее 20.12.2026 ", tab.OldestText); // локальное время
        Assert.False(tab.HasClosedSessions);
        Assert.Equal(30, tab.PruneDays);
    }

    [Fact]
    public async Task Супервизор_Завершить_ПодтверждениеInline_Запрос_Текст()
    {
        await using var supervisor = R08Supervisor(s => s.On(Methods.SupervisorShutdown, """{"closedSessions":1,"exitCode":0}"""));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Supervisor;
        Assert.False(tab.ConfirmShutdownCommand.CanExecute);

        await tab.BeginShutdownCommand.ExecuteAsync();
        Assert.True(tab.IsConfirmingShutdown);
        await tab.CancelShutdownCommand.ExecuteAsync();
        Assert.False(tab.IsConfirmingShutdown);
        Assert.Equal(0, supervisor.Count(Methods.SupervisorShutdown));

        await tab.BeginShutdownCommand.ExecuteAsync();
        await tab.ConfirmShutdownCommand.ExecuteAsync();
        Assert.Equal("""{}""", supervisor.Request(Methods.SupervisorShutdown).Params!.Value.GetRawText());
        Assert.StartsWith("Супервизор завершается: закрыто сессий — 1, код выхода 0", tab.ShutdownText);
        Assert.False(tab.IsConfirmingShutdown);
        Assert.False(tab.BeginShutdownCommand.CanExecute); // второй раз не завершаем
    }

    [Fact]
    public async Task Хранение_ЧисткаСухойПрогонПотомУдаление_Экспорт_Вакуум_Очистка()
    {
        await using var supervisor = R08Supervisor(s =>
        {
            s.On(Methods.SessionList, OneClosedSession);
            s.On(Methods.StoragePrune, request => FakeSupervisor.Ok(request,
                PresentationTest.Params(request, ProtocolJson.Wire.StoragePruneParams).DryRun
                    ? """{"deletedSessions":3,"deletedEvents":400,"dryRun":true}"""
                    : """{"deletedSessions":3,"deletedEvents":400,"dryRun":false}"""));
            s.On(Methods.StorageExport, """{"path":"C:\\tmp\\rh\\exports\\s_1-2026-12-26.jsonl","events":7}""");
            s.On(Methods.StorageVacuum, "{}");
            s.On(Methods.StorageClear, """{"deletedSessions":5,"deletedEvents":1190}""");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Supervisor;
        var option = Assert.Single(tab.ClosedSessions);
        Assert.Equal(("s_1", "План"), (option.Value, option.Title.Split(" · ")[0]));
        Assert.True(tab.HasClosedSessions);
        Assert.False(tab.PruneConfirmCommand.CanExecute);
        Assert.False(tab.ExportCommand.CanExecute);

        tab.PruneDays = 7;
        await tab.PruneDryRunCommand.ExecuteAsync();
        Assert.Equal("""{"olderThanDays":7,"dryRun":true}""", supervisor.Request(Methods.StoragePrune).Params!.Value.GetRawText());
        Assert.Equal("Старше 7 дней будет удалено: 3 сессии, 400 событий.", tab.PrunePreviewText);
        Assert.True(tab.HasPrunePreview);
        Assert.True(tab.PruneConfirmCommand.CanExecute);

        await tab.PruneConfirmCommand.ExecuteAsync();
        Assert.Equal("""{"olderThanDays":7,"dryRun":false}""", supervisor.LastRequest(Methods.StoragePrune).Params!.Value.GetRawText());
        Assert.Null(tab.PrunePreviewText);
        Assert.Equal("Удалено: 3 сессии, 400 событий", tab.StorageText);

        tab.SelectedExportSession = option;
        Assert.True(tab.ExportCommand.CanExecute);
        await tab.ExportCommand.ExecuteAsync();
        Assert.Equal("""{"sessionId":"s_1"}""", supervisor.Request(Methods.StorageExport).Params!.Value.GetRawText());
        Assert.Equal(@"C:\tmp\rh\exports\s_1-2026-12-26.jsonl", tab.ExportPathText);
        Assert.Equal("Экспортировано событий: 7", tab.StorageText);

        await tab.VacuumCommand.ExecuteAsync();
        Assert.Equal(1, supervisor.Count(Methods.StorageVacuum));
        Assert.Equal("База перестроена: 512 КБ → 512 КБ", tab.StorageText);

        Assert.False(tab.ConfirmClearCommand.CanExecute);
        await tab.BeginClearCommand.ExecuteAsync();
        Assert.True(tab.IsClearConfirming);
        await tab.CancelClearCommand.ExecuteAsync();
        Assert.False(tab.IsClearConfirming);
        await tab.BeginClearCommand.ExecuteAsync();
        await tab.ConfirmClearCommand.ExecuteAsync();
        Assert.Equal("""{"confirm":true}""", supervisor.Request(Methods.StorageClear).Params!.Value.GetRawText()); // без confirm супервизор ответил бы -32602
        Assert.False(tab.IsClearConfirming);
        Assert.Equal("Удалено всё, кроме живых: 5 сессий, 1190 событий", tab.StorageText);
        Assert.Null(tab.Error);
    }

    [Fact]
    public async Task Хранение_ЧисткаСухойПрогонПусто_БезКнопокУдаления()
    {
        await using var supervisor = R08Supervisor(s => s.On(Methods.StoragePrune, """{"deletedSessions":0,"deletedEvents":0,"dryRun":true}"""));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Supervisor;
        await tab.PruneDryRunCommand.ExecuteAsync();
        Assert.Null(tab.PrunePreviewText); // удалять нечего — «Удалить» не предлагаем
        Assert.False(tab.PruneConfirmCommand.CanExecute);
        Assert.Equal("Старше 30 дней ничего нет.", tab.StorageText);
    }
}
