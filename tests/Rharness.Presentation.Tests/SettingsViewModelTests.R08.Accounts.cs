using System.Text.Json;
using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>R0.8d: настройки · Аккаунты — «База по умолчанию» селектами (defaults/set, сброс), разворот моделей и «показать все», адрес за «изменить адрес».</summary>
public partial class SettingsViewModelTests
{
    private const string AnthropicModels =
        """{"accountId":"acc_2","models":[{"id":"claude-opus-4-6","displayName":"Claude Opus 4.6"},{"id":"claude-sonnet-4-6"},{"id":"ft-custom-1"}],"fetchedAt":"2026-12-26T12:00:00.000Z","fromCache":false}""";

    /// <summary>Эхо defaults/set: что прислали — то и сохранено.</summary>
    private static void EchoDefaults(FakeSupervisor s) => s.On(Methods.DefaultsSet, request =>
        RpcMessage.Success(request.Id!.Value, JsonSerializer.SerializeToElement(PresentationTest.Params(request, ProtocolJson.Wire.DefaultsSetParams), ProtocolJson.Wire.DefaultsSetParams)));

    [Fact]
    public async Task Аккаунты_БазаПоУмолчанию_Селекты_Запросы_Сброс()
    {
        await using var supervisor = KeyAccountsSupervisor(s =>
        {
            EchoDefaults(s);
            s.On(Methods.AccountsList, AnthropicListed);
            s.On(Methods.AccountsModels, AnthropicModels);
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Accounts;
        var acc = tab.Accounts[0];
        Assert.Equal(["Claude API", "Claude Code (OAuth)"], tab.DefaultAccountOptions.Select(option => option.Title).ToArray());
        Assert.Null(tab.SelectedDefaultAccount);
        Assert.False(tab.HasDefaults);
        Assert.Equal(["по умолчанию"], tab.DefaultModelOptions.Select(option => option.Title).ToArray());

        tab.SelectedDefaultAccount = tab.DefaultAccountOptions[0];
        await PresentationTest.UntilAsync(() => acc.IsDefault && acc.Models.HasModels); // аккаунт — в базу, модели подгрузились
        var set = PresentationTest.Params(supervisor.Request(Methods.DefaultsSet), ProtocolJson.Wire.DefaultsSetParams);
        Assert.Equal(("claude", "acc_2", (string?)null), (set.Harness, set.AccountId, set.Model));
        Assert.True(tab.HasDefaults);
        Assert.Same(acc, tab.SelectedDefaultAccount!.Value);
        await PresentationTest.UntilAsync(() => tab.DefaultModelOptions.Count == 4); // варианты модели пересобираются после загрузки моделей — асинхронно
        Assert.Equal(["по умолчанию", "Claude Opus 4.6", "claude-sonnet-4-6", "ft-custom-1"], tab.DefaultModelOptions.Select(option => option.Title).ToArray()); // весь список, без «известных/других»
        Assert.Equal("по умолчанию", tab.SelectedDefaultModel!.Title);

        tab.SelectedDefaultAccount = null; // сброс выделения из UI базу не трогает
        Assert.Same(acc, tab.SelectedDefaultAccount!.Value);
        Assert.Equal(1, supervisor.Count(Methods.DefaultsSet));

        tab.SelectedDefaultModel = tab.DefaultModelOptions[1];
        await PresentationTest.UntilAsync(() => acc.Models.SelectedId == "claude-opus-4-6");
        set = PresentationTest.Params(supervisor.LastRequest(Methods.DefaultsSet), ProtocolJson.Wire.DefaultsSetParams);
        Assert.Equal(("acc_2", "claude-opus-4-6"), (set.AccountId, set.Model));
        Assert.Equal("База для claude: Claude API · claude-opus-4-6", tab.DefaultsText); // id модели, не имя

        await tab.ResetDefaultsCommand.ExecuteAsync();
        set = PresentationTest.Params(supervisor.LastRequest(Methods.DefaultsSet), ProtocolJson.Wire.DefaultsSetParams);
        Assert.Equal(("claude", null, null), (set.Harness, set.AccountId, set.Model));
        Assert.False(tab.HasDefaults);
        Assert.Null(tab.SelectedDefaultAccount);
        Assert.False(acc.IsDefault);
        Assert.Equal("База для claude не задана", tab.DefaultsText);
    }

    [Fact]
    public async Task Аккаунты_Форма_АдресЗаИзменить_СелектПровайдера_ПодсказкаКлюча()
    {
        await using var supervisor = KeyAccountsSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Accounts;
        await tab.NewAccountCommand.ExecuteAsync();
        var editor = tab.Editor!;
        Assert.False(editor.IsBaseUrlVisible);
        Assert.Equal("изменить адрес", editor.ToggleBaseUrlText);
        editor.BaseUrl = "https://proxy.example.com";
        await editor.ToggleBaseUrlCommand.ExecuteAsync();
        Assert.True(editor.IsBaseUrlVisible);
        Assert.Equal(("стандартный адрес", "https://proxy.example.com"), (editor.ToggleBaseUrlText, editor.BaseUrl));
        await editor.ToggleBaseUrlCommand.ExecuteAsync();
        Assert.Equal(("", false), (editor.BaseUrl, editor.IsBaseUrlVisible)); // «стандартный адрес» — сброс

        editor.SelectedProviderOption = AccountEditorViewModel.Providers[1];
        Assert.Equal(AccountProvider.Zai, editor.SelectedProvider);
        Assert.Equal("Z.ai", editor.SelectedProviderOption.Title);
        Assert.Equal("ключ провайдера — хранится у супервизора, в канале только при сохранении", editor.ApiKeyHint);
        Assert.Equal("Новый аккаунт", editor.Title);
    }

    [Fact]
    public async Task Аккаунты_Модели_РазворотЗагружает_ПоказатьВсе_Сводка()
    {
        await using var supervisor = KeyAccountsSupervisor(s =>
        {
            EchoDefaults(s);
            s.On(Methods.AccountsList, AnthropicListed);
            s.On(Methods.AccountsModels, AnthropicModels);
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Accounts;
        var acc = tab.Accounts[0];
        var oauth = tab.Accounts[1];
        Assert.True(acc.CanListModels);
        Assert.False(oauth.CanListModels); // native OAuth — ключа у супервизора нет
        Assert.False(oauth.ToggleModelsCommand.CanExecute);
        Assert.Equal("модели", acc.ModelsToggleText);
        Assert.False(acc.AreModelsOpen);

        await acc.ToggleModelsCommand.ExecuteAsync();
        Assert.Equal(1, supervisor.Count(Methods.AccountsModels)); // первый разворот — список сам
        Assert.True(acc.AreModelsOpen);
        Assert.Equal("скрыть модели", acc.ModelsToggleText);
        Assert.Equal(3, acc.Models.All.Count);
        await acc.ToggleModelsCommand.ExecuteAsync();
        Assert.False(acc.AreModelsOpen);
        Assert.Equal("модели (3)", acc.ModelsToggleText);
        Assert.Equal(1, supervisor.Count(Methods.AccountsModels)); // повторно — без запроса

        Assert.Equal("показать все (1)", acc.Models.ShowAllText);
        await acc.Models.ToggleShowAllCommand.ExecuteAsync();
        Assert.Equal("только известные", acc.Models.ShowAllText);
        Assert.Equal("claude · API-ключ · Anthropic", acc.SummaryText);
        await acc.SetDefaultCommand.ExecuteAsync();
        Assert.Equal("claude · API-ключ · Anthropic · база", acc.SummaryText);
    }
}
