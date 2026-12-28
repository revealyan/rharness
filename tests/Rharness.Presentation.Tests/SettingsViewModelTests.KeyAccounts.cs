using System.Text.Json;
using Rharness.Presentation.Session;
using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>R0.8a: настройки · Аккаунты — создать по ключу (форма), ошибка канала, проверить, правка, удалить со сбросом базы.</summary>
public partial class SettingsViewModelTests
{
    private const string ZaiCreated =
        """{"account":{"id":"acc_1","harness":"claude","name":"Мой Z.ai","kind":"apiKey","status":"unknown","provider":"zai","hasKey":true,"createdAt":"2026-12-26T10:00:00.000Z"}}""";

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

/// <summary>Каталог с Codex (R0.11a): detect для него супервизор не умеет (-32014 accounts:codex), формы аккаунта — выбор харнеса.</summary>
private const string CatalogWithCodex =
    """{"harnesses":[{"name":"claude","title":"Claude Code","version":"2.1.354"},{"name":"codex","title":"Codex","version":"0.180.0"}]}""";

[Fact]
public async Task Аккаунты_Новый_ВыборХарнеса_Codex_ЗапросСЕгоHarness()
{
    await using var supervisor = KeyAccountsSupervisor(s => s.On(Methods.HarnessesCatalog, CatalogWithCodex));
    await using var app = await PresentationTest.ConnectAsync(supervisor);
    var tab = app.Settings!.Accounts;
    await tab.NewAccountCommand.ExecuteAsync();
    var editor = tab.Editor!;
    Assert.Equal(["Claude Code", "Codex"], editor.HarnessOptions.Select(option => option.Title).ToArray());
    Assert.True(editor.HasHarnessChoice);
    Assert.Equal("Claude Code", editor.SelectedHarnessOption.Title); // первый из каталога — как раньше
    editor.SelectedHarnessOption = editor.HarnessOptions[1];
    Assert.Equal("codex", editor.SelectedHarness);
    editor.Name = "Z.ai (Codex)";
    editor.SelectedProvider = AccountProvider.Zai;
    editor.ApiKey = "sk-zai-secret-0002";
    await editor.SaveCommand.ExecuteAsync();
    var parms = PresentationTest.Params(supervisor.Request(Methods.AccountsCreate), ProtocolJson.Wire.AccountsCreateParams);
    Assert.Equal(("codex", AccountProvider.Zai), (parms.Harness, parms.Provider));
}

[Fact]
public async Task Аккаунты_Обнаружить_ХарнесБезРодныхАккаунтовПропущен_НеОшибка()
{
    await using var supervisor = KeyAccountsSupervisor(s =>
    {
        s.On(Methods.HarnessesCatalog, CatalogWithCodex);
        s.On(Methods.AccountsDetect, request => PresentationTest.Params<Rharness.Protocol.AccountsDetectParams>(request, ProtocolJson.Wire.AccountsDetectParams).Harness == "codex"
            ? FakeSupervisor.Fail(request, (int)RpcErrorCode.NotSupported, "Этот харнес такого не умеет: accounts:codex")
            : FakeSupervisor.Ok(request, SettingsViewModelTests.Accounts));
    });
    await using var app = await PresentationTest.ConnectAsync(supervisor);
    var tab = app.Settings!.Accounts;
    await tab.DetectCommand.ExecuteAsync();
    Assert.Null(tab.Error); // Codex — только по ключу: искать нечего, красной строки нет (находка живой проверки R0.11b)
    Assert.Equal("Найдено: 2 аккаунта", tab.StatusText);
    Assert.Equal(2, tab.Accounts.Count);
    Assert.Equal(["claude", "codex"], supervisor.Requests.Where(r => r.Method == Methods.AccountsDetect) // по разу на харнес каталога: при подключении и по кнопке
        .Select(r => PresentationTest.Params<Rharness.Protocol.AccountsDetectParams>(r, ProtocolJson.Wire.AccountsDetectParams).Harness).Distinct().ToArray());
}
}
