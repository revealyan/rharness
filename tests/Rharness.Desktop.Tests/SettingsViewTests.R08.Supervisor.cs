using System.Text.Json;
using Avalonia.Controls;
using Rharness.Desktop.Views.Settings;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>
/// R0.8d: настройки · Супервизор — статус и журнал по кадру v2 «15 — Статус», «Завершить» с inline-подтверждением, «Перезапустить» выключено;
/// «Архив и хранение» по кадру v2 «14»: статистика, чистка (посчитать → удалить), экспорт, сжать, удалить всё (подтверждение); снимки r08-settings-supervisor*.
/// </summary>
public sealed partial class SettingsViewTests
{
    [Fact]
    public async Task R08_Supervisor_status_log_shutdown_confirm_and_storage_actions()
    {
        var supervisor = new FakeSupervisor(fake =>
        {
            HandshakeR08(fake);
            fake.On(Methods.SessionList, FakeSupervisor.OneClosedSession);
            fake.On(Methods.StoragePrune, request => RpcMessage.Success(request.Id!.Value, JsonDocument.Parse(
                JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, ProtocolJson.Wire.StoragePruneParams)!.DryRun
                    ? """{"deletedSessions":3,"deletedEvents":400,"dryRun":true}"""
                    : """{"deletedSessions":3,"deletedEvents":400,"dryRun":false}""").RootElement.Clone()));
            fake.On(Methods.StorageExport, """{"path":"C:\\tmp\\rh\\exports\\s_1-2026-12-26.jsonl","events":7}""");
            fake.On(Methods.StorageVacuum, "{}");
            fake.On(Methods.StorageClear, """{"deletedSessions":5,"deletedEvents":1190}""");
        });
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var tab = app.Settings!.Supervisor;
            await app.OpenSettings(tab);
            await Ui.UntilAsync(() => tab.HasStatus && tab.Stats is not null && !tab.IsBusy);
            window.UpdateLayout();
            Assert.True(window.Find<SupervisorTabView>()!.IsEffectivelyVisible);
            Assert.True(window.Find<StorageBlockView>()!.IsEffectivelyVisible);
            Assert.NotNull(window.VisibleText("child · stdio"));
            Assert.NotNull(window.VisibleText("pid 4242"));
            Assert.NotNull(window.VisibleText("1 живая сессия"));
            Assert.NotNull(window.VisibleText("Открыть каталог"));
            Assert.False(window.Button(tab.RestartCommand).IsEffectivelyEnabled); // child-режим: перезапускает оболочка
            Assert.NotNull(window.VisibleText("Архив и хранение"));
            Assert.NotNull(window.VisibleText("512 КБ"));
            Assert.NotNull(window.VisibleText("живых 1 · закрытых 3 · умерших 2"));
            window.Snapshot("r08-settings-supervisor");

            // «Завершить супервизор» → подтверждение → отмена; запроса нет
            window.Click(window.Button(tab.BeginShutdownCommand));
            await Ui.Flush();
            window.UpdateLayout();
            Assert.True(tab.IsConfirmingShutdown);
            Assert.NotNull(window.VisibleText("Завершить"));
            Assert.Empty(window.All<Button>(button => button.Command == tab.BeginShutdownCommand && button.IsEffectivelyVisible));
            window.Snapshot("r08-settings-supervisor-shutdown");
            window.Click(window.Button(tab.CancelShutdownCommand));
            await Ui.Flush();
            Assert.False(tab.IsConfirmingShutdown);
            Assert.Equal(0, supervisor.Count(Methods.SupervisorShutdown));

            // чистка: посчитать → превью → удалить
            await window.ClickScrolledAsync(window.Button(tab.PruneDryRunCommand));
            await Ui.UntilAsync(() => tab.HasPrunePreview);
            await Ui.Flush();
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("Старше 30 дней будет удалено: 3 сессии, 400 событий."));
            await window.ClickScrolledAsync(window.Button(tab.PruneConfirmCommand));
            await Ui.UntilAsync(() => !tab.HasPrunePreview && tab.StorageText is not null);
            await Ui.Flush();
            Assert.Equal(2, supervisor.Count(Methods.StoragePrune));
            Assert.NotNull(window.VisibleText("Удалено: 3 сессии, 400 событий"));

            // экспорт: выбор закрытой сессии → файл
            tab.SelectedExportSession = tab.ClosedSessions[0];
            await window.ClickScrolledAsync(window.Button(tab.ExportCommand));
            await Ui.UntilAsync(() => tab.ExportPathText is not null);
            await Ui.Flush();
            Assert.Equal(1, supervisor.Count(Methods.StorageExport));
            Assert.NotNull(window.VisibleText("Экспортировано событий: 7"));

            // сжать
            await window.ClickScrolledAsync(window.Button(tab.VacuumCommand));
            await Ui.UntilAsync(() => supervisor.Count(Methods.StorageVacuum) == 1 && tab.StorageText!.StartsWith("База перестроена"));
            await Ui.Flush();

            // удалить всё кроме живых → подтверждение → удалить
            await window.ClickScrolledAsync(window.Button(tab.BeginClearCommand));
            await Ui.Flush();
            window.UpdateLayout();
            Assert.True(tab.IsClearConfirming);
            Assert.NotNull(window.VisibleText("Удалить всё"));
            window.Snapshot("r08-settings-supervisor-clear");
            await window.ClickScrolledAsync(window.Button(tab.ConfirmClearCommand));
            await Ui.UntilAsync(() => !tab.IsClearConfirming && tab.StorageText!.StartsWith("Удалено всё"));
            await Ui.Flush();
            Assert.Equal(1, supervisor.Count(Methods.StorageClear));
            Assert.NotNull(window.VisibleText("Удалено всё, кроме живых: 5 сессий, 1190 событий"));
        });
    }
}
