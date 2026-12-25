using System.Text.Json;
using Rharness.Presentation.Session;
using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>R0.8a: настройки · Аккаунты — создать по ключу (форма), правка, удалить, проверить, модели (поиск / «показать все» / в базу), база и «Новая сессия».</summary>
public partial class SettingsViewModelTests
{
    private const string ZaiCreated =
        """{"account":{"id":"acc_1","harness":"claude","name":"Мой Z.ai","kind":"apiKey","status":"unknown","provider":"zai","hasKey":true,"createdAt":"2026-12-26T10:00:00.000Z"}}""";

    private const string AnthropicListed =
        """{"accounts":[{"id":"acc_2","harness":"claude","name":"Claude API","kind":"apiKey","status":"valid","provider":"anthropic","hasKey":true,"createdAt":"2026-12-26T10:00:00.000Z"},{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid"}]}""";

    /// <summary>Супервизор с R0.8a: accounts/create отвечает заготовкой Z.ai.</summary>
    private static FakeSupervisor KeyAccountsSupervisor(Action<FakeSupervisor>? configure = null) => new(s =>
    {
        s.On(Methods.Initialize, request => RpcMessage.Success(request.Id!.Value, PresentationTest.Element(FakeSupervisor.HandshakeKeyAccounts)));
        s.On(Methods.AccountsCreate, request => RpcMessage.Success(request.Id!.Value, PresentationTest.Element(ZaiCreated)));
        configure?.Invoke(s);
    });

    private static async Task<AccountItemViewModel> CreateZaiAsync(FakeSupervisor supervisor, AppViewModel app)
    {
        var tab = app.Settings!.Accounts;
        Assert.True(tab.SupportsKeyAccounts);
        await tab.NewAccountCommand.ExecuteAsync();
        Assert.True(tab.IsEditing);
        tab.Editor!.Name = "Мой Z.ai";
        tab.Editor.SelectedProvider = AccountProvider.Zai;
        tab.Editor.ApiKey = "sk-zai-secret-0001";
        tab.Editor.BaseUrl = "";
        await tab.Editor.SaveCommand.ExecuteAsync();
        Assert.Null(tab.Editor);
        return Assert.Single(tab.Accounts);
    }

    [Fact]
    public async Task Аккаунты_СоздатьПоКлючу_ЗапросССекретом_КарточкаБезНего()
    {
        await using var supervisor = KeyAccountsSupervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Accounts;
        var changed = 0;
        tab.Changed += () => changed++;

        var item = await CreateZaiAsync(supervisor, app);

        var parms = PresentationTest.Params(supervisor.Request(Methods.AccountsCreate), ProtocolJson.Wire.AccountsCreateParams);
        Assert.Equal(("Мой Z.ai", AccountKind.ApiKey, AccountProvider.Zai, "sk-zai-secret-0001"), (parms.Name, parms.Kind, parms.Provider, parms.ApiKey));
        Assert.Null(parms.BaseUrl);
        Assert.Equal(("API-ключ", "Z.ai", "••••", "стандартный адрес", "не проверен", false), (item.KindText, item.SourceText, item.Mask, item.BaseUrlText, item.StatusText, item.IsDefault));
        Assert.True(item.HasKey);
        Assert.True(item.DeleteCommand.CanExecute);
        Assert.Equal(1, changed);
    }

    [Fact]
    public async Task Аккаунты_Создать_ОшибкаКанала_ТекстВФормеФормаОткрыта()
    {
        await using var supervisor = KeyAccountsSupervisor(s => s.On(Methods.AccountsCreate, request =>
            RpcMessage.Failure(request.Id, new RpcError((int)RpcErrorCode.InvalidParams, "Invalid params", PresentationTest.Element("""{"field":"apiKey","reason":"missing"}""")))));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Accounts;
        await tab.NewAccountCommand.ExecuteAsync();
        tab.Editor!.Name = "x";
        tab.Editor.ApiKey = "k";

        await tab.Editor.SaveCommand.ExecuteAsync();

        Assert.NotNull(tab.Editor);
        Assert.Equal("Неверные параметры запроса.", tab.Editor.Error); // текст по коду -32602
        Assert.Empty(tab.Accounts);
    }

    [Fact]
    public async Task Аккаунты_ПроверитьИменованный_СтатусПротух_ПравкаИмеетЗначения()
    {
        await using var supervisor = KeyAccountsSupervisor(s => s.On(Methods.AccountsValidate,
            """{"status":"invalid","detail":"Ключ отклонён (HTTP 401).","checkedAt":"2026-12-26T10:05:00.123Z"}"""));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var item = await CreateZaiAsync(supervisor, app);

        await item.ValidateCommand.ExecuteAsync();

        Assert.Equal("acc_1", PresentationTest.Params(supervisor.Request(Methods.AccountsValidate), ProtocolJson.Wire.AccountsValidateParams).AccountId);
        Assert.Equal(("протух", "Ключ отклонён (HTTP 401)."), (item.StatusText, item.Detail));
        Assert.StartsWith("проверен ", item.CheckedText);

        await item.EditCommand.ExecuteAsync();
        Assert.Equal(("Мой Z.ai", AccountProvider.Zai, ""), (app.Settings!.Accounts.Editor!.Name, app.Settings.Accounts.Editor.SelectedProvider, app.Settings.Accounts.Editor.ApiKey));
        Assert.True(app.Settings.Accounts.Editor.SaveCommand.CanExecute); // правка: ключ не обязателен
        await app.Settings.Accounts.Editor.CancelCommand.ExecuteAsync();
        Assert.Null(app.Settings.Accounts.Editor);
    }

    [Fact]
    public async Task Аккаунты_Удалить_ЗапросУшёл_КарточкаУшла_БазаСброшена()
    {
        await using var supervisor = KeyAccountsSupervisor(s =>
        {
            s.On(Methods.DefaultsSet, """{"harness":"claude","accountId":"acc_1"}""");
            s.On(Methods.AccountsDelete, "{}");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var tab = app.Settings!.Accounts;
        var item = await CreateZaiAsync(supervisor, app);
        await item.SetDefaultCommand.ExecuteAsync();
        Assert.True(item.IsDefault);
        Assert.Equal("База для claude: Мой Z.ai", tab.DefaultsText);

        await item.DeleteCommand.ExecuteAsync();

        Assert.Equal("""{"accountId":"acc_1"}""", supervisor.Request(Methods.AccountsDelete).Params!.Value.GetRawText());
        Assert.Empty(tab.Accounts);
        Assert.Equal("База для claude не задана", tab.DefaultsText);
    }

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
