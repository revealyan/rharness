using System.Text.Json;
using Avalonia.Controls;
using Rharness.Desktop.Views.Settings;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>R0.8d: настройки · Навыки — индекс по запросу, «Установить», «Мои» (вкл/выкл, удалить); снимок r08-settings-skills.</summary>
public sealed partial class SettingsViewTests
{
    [Fact]
    public async Task R08_Skills_registry_install_toggle_remove()
    {
        var supervisor = new FakeSupervisor(fake =>
        {
            HandshakeR08(fake);
            fake.On(Methods.SkillsRegistry, FakeSupervisor.SkillsRegistry);
            fake.On(Methods.SkillsInstall, FakeSupervisor.SkillPdf);
            fake.On(Methods.SkillsToggle, request =>
            {
                var parms = JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, ProtocolJson.Wire.SkillsToggleParams)!;
                return RpcMessage.Success(request.Id!.Value, JsonSerializer.SerializeToElement(new SkillInfo("anthropics/skills/pdf", "pdf", parms.Enabled == true), ProtocolJson.Wire.SkillInfo));
            });
            fake.On(Methods.SkillsRemove, "{}");
        });
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var skills = app.Settings!.Skills;
            await app.OpenSettings(skills);
            skills.Search = "pdf"; // индекс — по запросу (skills.sh без запроса отвечает 400)
            await skills.SearchCommand.ExecuteAsync();
            await Ui.UntilAsync(() => skills.IsRegistryLoaded && !skills.IsRegistryBusy); // результат применяется через Post в UI-поток
            window.UpdateLayout();
            Assert.True(window.Find<SkillsTabView>()!.IsEffectivelyVisible);
            Assert.NotNull(window.VisibleText("Навыки"));
            Assert.NotNull(window.VisibleText("anthropics/skills · pdf"));
            Assert.NotNull(window.VisibleText("react-best-practices"));
            Assert.NotNull(window.VisibleText("Найдено: 2 навыка по запросу «pdf»"));
            Assert.NotNull(window.VisibleText("Навыков нет — установите из реестра слева."));

            var pdf = skills.Registry[0];
            window.Click(window.Button(skills.InstallCommand, pdf));
            await Ui.UntilAsync(() => pdf.IsInstalled && skills.Skills.Count == 1);
            await Ui.Flush();
            window.UpdateLayout();
            Assert.Equal(1, supervisor.Count(Methods.SkillsInstall));
            Assert.NotNull(window.VisibleText("установлен"));

            var item = skills.Skills[0];
            Assert.Equal(("pdf", "включён", "Выключить"), (item.Name, item.StateText, item.ToggleText));
            window.Snapshot("r08-settings-skills");

            window.Click(window.Button(item.ToggleCommand));
            await Ui.UntilAsync(() => !item.IsEnabled && !item.IsBusy);
            await Ui.Flush();
            window.UpdateLayout();
            Assert.Equal(1, supervisor.Count(Methods.SkillsToggle));
            Assert.NotNull(window.VisibleText("выключен"));
            Assert.NotNull(window.VisibleText("Включить"));

            window.Click(window.Button(item.RemoveCommand));
            await Ui.UntilAsync(() => skills.Skills.Count == 0);
            await Ui.Flush();
            window.UpdateLayout();
            Assert.Equal(1, supervisor.Count(Methods.SkillsRemove));
            Assert.False(pdf.IsInstalled);
            Assert.NotNull(window.VisibleText("Установить"));
        });
    }
}
