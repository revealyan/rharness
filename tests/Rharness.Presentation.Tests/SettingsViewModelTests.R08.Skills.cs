using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>R0.8d: настройки · Навыки — индекс по заходу на вкладку, установка, вкл/выкл, удаление, ошибка индекса.</summary>
public partial class SettingsViewModelTests
{
    private const string SkillPdfOff =
        """{"id":"anthropics/skills/pdf","name":"pdf","enabled":false,"description":"PDF processing","source":"anthropics/skills"}""";

    [Fact]
    public async Task Навыки_ИндексПоЗапросу_Установить_ВклВыкл_Удалить()
    {
        await using var supervisor = R08Supervisor(s =>
        {
            s.On(Methods.SkillsRegistry, FakeSupervisor.SkillsRegistry);
            s.On(Methods.SkillsInstall, FakeSupervisor.SkillPdf);
            s.On(Methods.SkillsToggle, SkillPdfOff);
            s.On(Methods.SkillsRemove, "{}");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var skills = app.Settings!.Skills;
        Assert.Equal(0, supervisor.Count(Methods.SkillsRegistry)); // при подключении индекс не спрашиваем
        Assert.Equal(1, supervisor.Count(Methods.SkillsList));
        Assert.True(skills.RegistryHintVisible);

        app.Settings.SelectedTab = skills; // заход на вкладку индекс не спрашивает: skills.sh без запроса отвечает 400 (живьём)
        await PresentationTest.BarrierAsync(app.Client!);
        Assert.Equal(0, supervisor.Count(Methods.SkillsRegistry));

        skills.Search = "pdf";
        await skills.SearchCommand.ExecuteAsync();
        Assert.Equal("pdf", PresentationTest.Params(supervisor.Request(Methods.SkillsRegistry), ProtocolJson.Wire.SkillsRegistryParams).Query);
        Assert.Equal(2, skills.Registry.Count);
        var pdf = skills.Registry[0];
        Assert.Equal(("anthropics/skills · pdf", "pdf", "Установить"), (pdf.SourceText, pdf.Name, pdf.InstallText));
        Assert.Equal("Найдено: 2 навыка по запросу «pdf»", skills.RegistryStatusText);
        Assert.False(skills.HasSkills);

        skills.InstallCommand.Execute(pdf);
        await PresentationTest.UntilAsync(() => pdf.IsInstalled && !pdf.IsInstalling); // команда только запускает — ждём
        Assert.Equal("""{"id":"anthropics/skills/pdf"}""", supervisor.Request(Methods.SkillsInstall).Params!.Value.GetRawText());
        var item = Assert.Single(skills.Skills);
        Assert.Equal(("pdf", true, "включён", "Выключить"), (item.Name, item.IsEnabled, item.StateText, item.ToggleText));
        Assert.True(skills.HasSkills);
        Assert.True(pdf.IsInstalled);
        Assert.Equal("установлен", pdf.InstallText);
        Assert.False(skills.InstallCommand.CanExecute(pdf));

        await item.ToggleCommand.ExecuteAsync();
        Assert.Equal("""{"id":"anthropics/skills/pdf","enabled":false}""", supervisor.Request(Methods.SkillsToggle).Params!.Value.GetRawText());
        Assert.Equal(("выключен", "Включить"), (item.StateText, item.ToggleText));

        await item.RemoveCommand.ExecuteAsync();
        Assert.Equal("""{"id":"anthropics/skills/pdf"}""", supervisor.Request(Methods.SkillsRemove).Params!.Value.GetRawText());
        Assert.Empty(skills.Skills);
        Assert.False(pdf.IsInstalled);
        Assert.Null(skills.Error);
    }

    [Fact]
    public async Task Навыки_ИндексНедоступен_УстановкаУпала_Тексты()
    {
        await using var supervisor = R08Supervisor(s =>
        {
            s.On(Methods.SkillsRegistry, request => FakeSupervisor.Fail(request, -32043, "skills registry unavailable", """{"reason":"network"}"""));
            s.On(Methods.SkillsInstall, request => FakeSupervisor.Fail(request, -32044, "skill install failed", """{"id":"anthropics/skills/pdf","reason":"invalidArchive","detail":"no SKILL.md"}"""));
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var skills = app.Settings!.Skills;
        await skills.SearchRegistryAsync();
        Assert.Equal("Индекс недоступен: Индекс навыков не ответил: сеть или таймаут.", skills.RegistryStatusText);
        Assert.Null(skills.Error);

        var entry = new SkillRegistryItemViewModel(new SkillRegistryEntry("anthropics/skills/pdf", "pdf"), skills.InstallCommand);
        skills.Registry.Add(entry);
        await skills.InstallAsync(entry);
        Assert.Equal("Навык не установился: в архиве нет SKILL.md или он выходит за каталог — no SKILL.md.", entry.Error);
        Assert.False(entry.IsInstalled);
        Assert.False(entry.IsInstalling);
        Assert.Empty(skills.Skills);
    }
}
