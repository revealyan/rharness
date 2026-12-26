using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>R0.8d: настройки · MCP — реестр по заходу на вкладку, установка с формой значений, ошибки реестра. «Мои серверы» — SettingsViewModelTests.R08.McpServers.cs.</summary>
public partial class SettingsViewModelTests
{
    /// <summary>Супервизор с R0.8b/c: реестры, lifecycle, хранение, лимиты.</summary>
    private static FakeSupervisor R08Supervisor(Action<FakeSupervisor>? configure = null) => new(s =>
    {
        s.On(Methods.Initialize, request => RpcMessage.Success(request.Id!.Value, PresentationTest.Element(FakeSupervisor.HandshakeR08)));
        configure?.Invoke(s);
    });

    [Fact]
    public async Task Mcp_Реестр_ПоЗаходуНаВкладку_ПоИсковойСтроке_ОшибкаТекстом()
    {
        await using var supervisor = R08Supervisor(s => s.On(Methods.McpRegistry, FakeSupervisor.McpRegistryContext7));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var mcp = app.Settings!.Mcp;
        Assert.Equal(0, supervisor.Count(Methods.McpRegistry)); // при подключении публичный реестр не спрашиваем
        Assert.Equal(1, supervisor.Count(Methods.McpList)); // только свой список
        Assert.True(mcp.RegistryHintVisible);
        Assert.Null(mcp.Error);

        app.Settings.SelectedTab = mcp;
        await PresentationTest.UntilAsync(() => mcp.IsRegistryLoaded && !mcp.IsRegistryBusy); // запрос уходит из обработчика выделения — ждём загрузку
        Assert.Equal(1, supervisor.Count(Methods.McpRegistry));
        Assert.Null(PresentationTest.Params(supervisor.Request(Methods.McpRegistry), ProtocolJson.Wire.McpRegistryParams).Query);
        var ctx = Assert.Single(mcp.Registry);
        Assert.Equal(("context7", "npm · npx -y @upstash/context7-mcp@1.0.25", 1, "Установить…"), (ctx.ServerName, ctx.LaunchText, ctx.SecretCount, ctx.InstallText));
        Assert.StartsWith("Найдено: 1 сервер · популярное", mcp.RegistryStatusText);
        Assert.False(mcp.HasMore);

        mcp.Search = "git";
        await mcp.SearchCommand.ExecuteAsync();
        Assert.Equal("git", PresentationTest.Params(supervisor.LastRequest(Methods.McpRegistry), ProtocolJson.Wire.McpRegistryParams).Query);
        app.Settings.SelectedTab = mcp;
        await PresentationTest.UntilAsync(() => mcp.IsRegistryLoaded && !mcp.IsRegistryBusy); // запрос уходит из обработчика выделения — ждём загрузку
        Assert.Equal(2, supervisor.Count(Methods.McpRegistry)); // повторный заход — не спрашиваем
    }

    [Fact]
    public async Task Mcp_РеестрНедоступен_ТекстВСтатусеНеВоВкладке()
    {
        await using var supervisor = R08Supervisor(s => s.On(Methods.McpRegistry, request => FakeSupervisor.Fail(request, -32040, "mcp registry unavailable", """{"reason":"timeout"}""")));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var mcp = app.Settings!.Mcp;
        await mcp.SearchRegistryAsync();
        Assert.Equal("Реестр недоступен: Публичный реестр MCP не ответил: сеть или таймаут.", mcp.RegistryStatusText);
        Assert.Null(mcp.Error);
        Assert.True(mcp.IsRegistryLoaded);
        Assert.False(mcp.RegistryHintVisible);
    }

    [Fact]
    public async Task Mcp_УстановитьИзРеестра_ФормаНеобязательногоСекрета_ЗапросСЗначениями()
    {
        await using var supervisor = R08Supervisor(s =>
        {
            s.On(Methods.McpRegistry, FakeSupervisor.McpRegistryContext7);
            s.On(Methods.McpAdd, FakeSupervisor.McpServerCtx);
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var mcp = app.Settings!.Mcp;
        var changed = 0;
        mcp.Changed += () => changed++;
        await mcp.SearchRegistryAsync();
        var ctx = mcp.Registry[0];

        await mcp.InstallAsync(ctx);
        Assert.True(mcp.IsSecretFormOpen);
        var form = mcp.SecretForm!;
        Assert.Equal("Установить «Context7»", form.Title);
        var field = Assert.Single(form.Fields);
        Assert.Equal(("CONTEXT7_API_KEY", false, "API key for authentication"), (field.Name, field.IsRequired, field.Hint));
        Assert.True(form.CanConfirm); // необязательное — можно пустым
        field.Value = "ctx-key-123456";
        await form.ConfirmCommand.ExecuteAsync();

        var add = PresentationTest.Params(supervisor.Request(Methods.McpAdd), ProtocolJson.Wire.McpAddParams);
        Assert.Equal(("context7", "io.github.upstash/context7", "1.0.0"), (add.Name, add.RegistryId, add.RegistryVersion)); // имя — последний сегмент id
        Assert.Equal("ctx-key-123456", add.Env!["CONTEXT7_API_KEY"]);
        Assert.Null(add.Spec);
        Assert.Null(add.Headers);
        Assert.False(mcp.IsSecretFormOpen);
        var server = Assert.Single(mcp.Servers);
        Assert.Equal(("ctx", "npx -y @upstash/context7-mcp@1.0.25", true, "включён", "из реестра"), (server.Name, server.LaunchText, server.IsEnabled, server.StateText, server.SourceText));
        Assert.Equal(["CONTEXT7_API_KEY = …6789"], server.SecretLines); // в ответах — маски
        Assert.True(ctx.IsInstalled);
        Assert.False(mcp.InstallCommand.CanExecute(ctx));
        Assert.Equal(1, changed);
    }

    [Fact]
    public async Task Mcp_Установить_ОшибкаСпецификации_ТекстВФормеФормаОткрыта()
    {
        await using var supervisor = R08Supervisor(s =>
        {
            s.On(Methods.McpRegistry, FakeSupervisor.McpRegistryContext7);
            s.On(Methods.McpAdd, request => FakeSupervisor.Fail(request, -32042, "Invalid spec", """{"reason":"nameTaken","field":"name"}"""));
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var mcp = app.Settings!.Mcp;
        await mcp.SearchRegistryAsync();
        var ctx = mcp.Registry[0];
        await mcp.InstallAsync(ctx);
        await mcp.SecretForm!.ConfirmCommand.ExecuteAsync();
        Assert.True(mcp.IsSecretFormOpen);
        Assert.Equal("Негодная спецификация сервера: имя уже занято.", mcp.SecretForm!.Error);
        Assert.False(ctx.IsInstalled);
        Assert.False(ctx.IsInstalling);
        await mcp.SecretForm!.CancelCommand.ExecuteAsync();
        Assert.False(mcp.IsSecretFormOpen);
    }
}
