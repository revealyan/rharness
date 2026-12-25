using System.Text.Json;
using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>R0.8a: настройки · Аккаунты — модели провайдера (поиск, «показать все», выбор в базу) и «Новая сессия» с базой харнеса.</summary>
public partial class SettingsViewModelTests
{
    private const string AnthropicListed =
        """{"accounts":[{"id":"acc_2","harness":"claude","name":"Claude API","kind":"apiKey","status":"valid","provider":"anthropic","hasKey":true,"createdAt":"2026-12-26T10:00:00.000Z"},{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid"}]}""";

    [Fact]
    public async Task Аккаунты_Модели_ИзвестныеПервыми_ПоискПоВсему_ПоказатьВсе_МодельВБазу()
    {
        await using var supervisor = KeyAccountsSupervisor(s =>
        {
            s.On(Methods.AccountsList, AnthropicListed);
            s.On(Methods.AccountsModels, """{"accountId":"acc_2","models":[{"id":"claude-opus-4-6","displayName":"Claude Opus 4.6"},{"id":"claude-sonnet-4-6"},{"id":"ft-custom-1"}],"fetchedAt":"2026-12-26T12:00:00.000Z","fromCache":false}""");
            s.On(Methods.DefaultsSet, """{"harness":"claude","accountId":"acc_2","model":"claude-opus-4-6"}""");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var item = app.Settings!.Accounts.Accounts[0];
        Assert.True(item.LoadModelsCommand.CanExecute);

        await item.LoadModelsCommand.ExecuteAsync();

        Assert.Equal("acc_2", PresentationTest.Params(supervisor.Request(Methods.AccountsModels), ProtocolJson.Wire.AccountsModelsParams).AccountId);
        Assert.Equal(["claude-opus-4-6", "claude-sonnet-4-6"], item.Models.Visible.Select(m => m.Id).ToArray()); // без «показать все» — только известные
        Assert.Equal(1, item.Models.HiddenCount);
        Assert.Equal("Claude Opus 4.6", item.Models.Visible[0].Title);
        Assert.StartsWith("Модели (3) · от провайдера", item.Models.StatusText);

        item.Models.ShowAll = true;
        Assert.Equal(["claude-opus-4-6", "claude-sonnet-4-6", "ft-custom-1"], item.Models.Visible.Select(m => m.Id).ToArray()); // известные первыми
        item.Models.Search = "custom";
        Assert.Equal(["ft-custom-1"], item.Models.Visible.Select(m => m.Id).ToArray()); // поиск — по всему списку
        item.Models.ShowAll = false;
        Assert.Equal(["ft-custom-1"], item.Models.Visible.Select(m => m.Id).ToArray()); // поиск ищет и в скрытых
        item.Models.Search = "нет-такой";
        Assert.Empty(item.Models.Visible);

        item.Models.Search = "";
        Assert.True(item.SelectModelCommand.CanExecute(item.Models.Visible[0]));
        await app.Settings.Accounts.SelectModelAsync(item, item.Models.Visible[0]); // команда только запускает — ждём сам вызов
        var set = PresentationTest.Params(supervisor.Request(Methods.DefaultsSet), ProtocolJson.Wire.DefaultsSetParams);
        Assert.Equal(("acc_2", "claude-opus-4-6"), (set.AccountId, set.Model));
        Assert.True(item.IsDefault);
        Assert.True(item.Models.Visible[0].IsSelected);
        Assert.Equal("База для claude: Claude API · claude-opus-4-6", app.Settings.Accounts.DefaultsText);
    }

    [Fact]
    public async Task НоваяСессия_БазаХарнесаВЧипахИПодписи()
    {
        await using var supervisor = KeyAccountsSupervisor(s =>
        {
            s.On(Methods.AccountsList, AnthropicListed);
            s.On(Methods.DefaultsGet, """{"harness":"claude","accountId":"acc_2","model":"claude-opus-4-6"}""");
            s.On(Methods.HarnessesStatus, FakeSupervisor.ClaudeInstalled);
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);

        var draft = PresentationTest.Draft(app.Shell!);

        Assert.Equal("База: Claude API · claude-opus-4-6", app.Shell!.LaunchDefaultsText);
        Assert.Equal(("acc_2", "claude-opus-4-6"), (draft.Composer.Account.SelectedValue, draft.Composer.Model.Value));
        Assert.Contains("claude-opus-4-6", draft.Composer.BuildSpec("Привет").Model);
    }
}
