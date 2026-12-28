using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// R0.11b — переключатель харнеса в композере: чип «Харнес» из каталога (установленные выбираются, серые «не установлен →
/// Установить» по клику просят установку — настройки, вкладка «Харнесы», и <c>harnesses/install</c>); смена харнеса меняет
/// «Аккаунт» (аккаунты этого харнеса) и «Модель» (база харнеса, <c>defaults/get</c>). Старый супервизор без каталога —
/// варианты из установленных.
/// </summary>
public sealed class ComposerHarnessTests
{
    private const string Catalog =
        """{"harnesses":[{"name":"claude","title":"Claude Code","version":"2.1.354","sizeBytes":123456},{"name":"codex","title":"Codex","version":"0.50.0","sizeBytes":654321}]}""";

    private const string ClaudeOnlyInstalled =
        """{"harnesses":[{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":["thinking"]},{"name":"codex","state":"notInstalled","capabilities":[]}]}""";

    private const string MixedAccounts =
        """{"accounts":[{"id":"claude:oauth","harness":"claude","name":"Claude Code (OAuth)","kind":"native","source":"config","status":"valid"},{"id":"zai-claude","harness":"claude","name":"Z.ai (claude)","kind":"apiKey","status":"valid"},{"id":"zai-codex","harness":"codex","name":"Z.ai (codex)","kind":"apiKey","status":"valid"},{"id":"old-codex","harness":"codex","name":"Старый ключ","kind":"apiKey","status":"invalid"}]}""";

    private const string CodexInstalled =
        """{"harness":{"name":"codex","state":"installed","installedVersion":"0.50.0","path":"C:\\h\\codex.cmd","capabilities":["fileEdit","command"]}}""";

    /// <summary>База по харнесу: claude → Z.ai (claude) · glm-4.6; codex → Z.ai (codex) · gpt-5-codex.</summary>
    private static void Defaults(FakeSupervisor s) => s.On(Methods.DefaultsGet, request =>
        RpcMessage.Success(request.Id!.Value, PresentationTest.Element(PresentationTest.Params(request, ProtocolJson.Wire.DefaultsGetParams).Harness switch
        {
            "codex" => """{"harness":"codex","accountId":"zai-codex","model":"gpt-5-codex"}""",
            _ => """{"harness":"claude","accountId":"zai-claude","model":"glm-4.6"}""",
        })));

    private static FakeSupervisor Supervisor(Action<FakeSupervisor>? extra = null) => new(s =>
    {
        s.On(Methods.AccountsList, MixedAccounts);
        s.On(Methods.HarnessesCatalog, Catalog);
        s.On(Methods.HarnessesStatus, ClaudeOnlyInstalled);
        Defaults(s);
        extra?.Invoke(s);
    });

    [Fact]
    public async Task Каталог_УстановленныеВыбираются_СерыеНеУстановлены_СменаХарнеса_АккаунтыИМодельЭтогоХарнеса()
    {
        await using var supervisor = Supervisor();
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var composer = app.Shell!.NewSession().Composer;
        Assert.Equal(["claude", "codex"], composer.Harness.Options.Select(option => option.Value).ToArray());
        Assert.Equal(["Claude Code", "Codex"], composer.Harness.Options.Select(option => option.Title).ToArray());
        Assert.Equal([true, false], composer.Harness.Options.Select(option => option.IsEnabled).ToArray());
        Assert.Equal([null, "не установлен → Установить"], composer.Harness.Options.Select(option => option.Note).ToArray());
        Assert.Equal("Claude Code", composer.Harness.ValueText); // заголовок — HarnessNames, значение в спеке — имя
        Assert.Equal("claude", composer.Harness.SelectedValue); // выбран первый установленный
        Assert.Equal(["claude:oauth", "zai-claude"], composer.Account.Options.Select(option => option.Value).ToArray()); // только claude
        Assert.Equal("zai-claude", composer.Account.SelectedValue); // база claude
        Assert.Equal("glm-4.6", composer.Model.Value);

        // другой харнес — аккаунты его, база его
        composer.Harness.SelectedValue = "codex";
        Assert.Equal(["zai-codex", "old-codex"], composer.Account.Options.Select(option => option.Value).ToArray());
        Assert.Equal("zai-codex", composer.Account.SelectedValue);
        Assert.Equal("gpt-5-codex", composer.Model.Value);
        Assert.Equal("codex", composer.BuildSpec("вопрос").Harness);

        // перечитали контекст (например, после установки харнеса в настройках) — выбор черновика и его аккаунт сохранены
        composer.Model.Value = "свой-выбор";
        await app.RefreshReadinessAsync();
        await app.ReadinessRefresh;
        Assert.Equal(("codex", "zai-codex", "свой-выбор"), (composer.Harness.SelectedValue, composer.Account.SelectedValue, composer.Model.Value));

        // база без аккаунта — рабочий аккаунт харнеса, а не первый попавшийся (invalid — последним)
        supervisor.On(Methods.DefaultsGet, request => RpcMessage.Success(request.Id!.Value, PresentationTest.Element("""{"harness":"codex"}""")));
        await app.RefreshReadinessAsync();
        await app.ReadinessRefresh;
        var fresh = app.Shell.NewSession().Composer;
        fresh.Harness.SelectedValue = "codex";
        Assert.Equal(("zai-codex", string.Empty), (fresh.Account.SelectedValue, fresh.Model.Value));
    }

    [Fact]
    public async Task СерыйНеУстановлен_КликНеВыбирает_ПроситУстановку_НастройкиХарнесы_Install_ПотомВыбирается()
    {
        var installed = false;
        await using var supervisor = Supervisor(s =>
        {
            s.On(Methods.HarnessesStatus, request => FakeSupervisor.Ok(request, installed ? BothInstalled : ClaudeOnlyInstalled));
            s.On(Methods.HarnessesInstall, request =>
            {
                installed = true;
                return FakeSupervisor.Ok(request, CodexInstalled);
            });
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var composer = app.Shell!.NewSession().Composer;
        var grey = composer.Harness.Options[1];
        var requested = new List<string?>();
        composer.HarnessInstallRequested += requested.Add;

        composer.Harness.ActivateOption(grey);
        Assert.Equal(["codex"], requested);
        Assert.Equal("claude", composer.Harness.SelectedValue); // серый не выбирается
        await PresentationTest.UntilAsync(() => app.Settings!.Harnesses.Harnesses.Any(item => item.Name == "codex" && item.State == HarnessState.Installed));
        await app.ReadinessRefresh; // установка меняет «готово» → контекст запуска обновился
        Assert.Equal("codex", PresentationTest.Params(supervisor.Request(Methods.HarnessesInstall), ProtocolJson.Wire.HarnessesInstallParams).Harness);
        Assert.True(app.IsOnSettings);
        Assert.Equal(app.Settings!.Harnesses, app.Settings.SelectedTab); // установка — как в вкладке «Харнесы», с прогрессом
        Assert.True(app.Shell.NewSession().Composer.Harness.Options[1].IsEnabled); // установился — уже не серый

        // обычный вариант — выбор, без запроса установки
        composer.Harness.ActivateOption(composer.Harness.Options[0]);
        Assert.Equal("claude", composer.Harness.SelectedValue);
        Assert.Single(requested);
    }

    [Fact]
    public async Task СтарыйСупервизорБезКаталога_ВариантыИзУстановленных_ЗаголовокТотЖе()
    {
        await using var supervisor = Supervisor(s => s.On(Methods.HarnessesCatalog, request => FakeSupervisor.Fail(request, -32601, "method not found")));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var composer = app.Shell!.NewSession().Composer;
        Assert.Equal(["claude"], composer.Harness.Options.Select(option => option.Value).ToArray());
        Assert.Equal("Claude Code", composer.Harness.ValueText);
        Assert.True(composer.Harness.Options[0].IsEnabled);
    }

    private const string BothInstalled =
        """{"harnesses":[{"name":"claude","state":"installed","installedVersion":"2.1.354","path":"C:\\h\\claude.cmd","capabilities":["thinking"]},{"name":"codex","state":"installed","installedVersion":"0.50.0","path":"C:\\h\\codex.cmd","capabilities":["fileEdit"]}]}""";
}
