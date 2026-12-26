using System.Text.Json;
using Rharness.Presentation.Settings;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>R0.8d: настройки · MCP — «Мои серверы»: вкл/выкл, изменить (только имя / спека целиком со значениями заново), добавить вручную, удалить.</summary>
public partial class SettingsViewModelTests
{
    private const string ServerCtxOff =
        """{"id":"m_1","name":"ctx","transport":"stdio","enabled":false,"source":"registry","command":"npx","args":["-y","@upstash/context7-mcp@1.0.25"],"env":{"CONTEXT7_API_KEY":"…6789"}}""";

    private const string TwoServers =
        """{"servers":[{"id":"m_1","name":"ctx","transport":"stdio","enabled":true,"source":"registry","command":"npx","args":["-y","@upstash/context7-mcp@1.0.25"],"env":{"CONTEXT7_API_KEY":"…6789"}},{"id":"m_2","name":"fs","transport":"http","enabled":false,"source":"manual","url":"https://mcp.example.com/mcp"}]}""";

    [Fact]
    public async Task Mcp_МоиСерверы_ВклВыкл_ИзменитьТолькоИмя_ИзменитьСпеку_Вручную_Удалить()
    {
        await using var supervisor = R08Supervisor(s =>
        {
            s.On(Methods.McpList, TwoServers);
            s.On(Methods.McpToggle, ServerCtxOff);
            // эхо: что прислали — то и храним (спека или только имя)
            s.On(Methods.McpUpdate, request =>
            {
                var parms = PresentationTest.Params(request, ProtocolJson.Wire.McpUpdateParams);
                var spec = parms.Spec;
                var info = new McpServerInfo("m_1", parms.Name ?? "ctx", spec?.Transport ?? McpTransport.Stdio, true, McpSource.Registry,
                    spec?.Command ?? "npx", spec?.Args ?? ["-y", "@upstash/context7-mcp@1.0.25"],
                    spec?.Env ?? new Dictionary<string, string> { ["CONTEXT7_API_KEY"] = "…6789" }, spec?.Url, spec?.Headers); // без спеки — прежние маски
                return RpcMessage.Success(request.Id!.Value, JsonSerializer.SerializeToElement(info, ProtocolJson.Wire.McpServerInfo));
            });
            s.On(Methods.McpAdd, request =>
            {
                var parms = PresentationTest.Params(request, ProtocolJson.Wire.McpAddParams);
                var spec = parms.Spec!;
                var info = new McpServerInfo("m_3", parms.Name, spec.Transport, true, McpSource.Manual, spec.Command, spec.Args, spec.Env, spec.Url, spec.Headers);
                return RpcMessage.Success(request.Id!.Value, JsonSerializer.SerializeToElement(info, ProtocolJson.Wire.McpServerInfo));
            });
            s.On(Methods.McpRemove, "{}");
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var mcp = app.Settings!.Mcp;
        Assert.Equal(2, mcp.Servers.Count);
        Assert.True(mcp.HasServers);
        var ctx = mcp.Servers[0];
        var fs = mcp.Servers[1];

        await ctx.ToggleCommand.ExecuteAsync();
        Assert.Equal("""{"id":"m_1","enabled":false}""", supervisor.Request(Methods.McpToggle).Params!.Value.GetRawText());
        Assert.Equal(("выключен", "Включить"), (ctx.StateText, ctx.ToggleText));

        await ctx.EditCommand.ExecuteAsync();
        var editor = mcp.Editor!;
        Assert.Equal(("Сервер «ctx»", false, 1, "…6789"), (editor.Title, editor.IsSpecChanged, editor.Variables.Count, editor.Variables[0].Mask!)); // маска — как отдал список
        editor.Name = "ctx2";
        Assert.True(editor.CanSave); // спека не менялась — секреты не трогаем
        await editor.SaveCommand.ExecuteAsync();
        var update = PresentationTest.Params(supervisor.Request(Methods.McpUpdate), ProtocolJson.Wire.McpUpdateParams);
        Assert.Equal(("m_1", "ctx2"), (update.Id, update.Name));
        Assert.Null(update.Spec);
        Assert.Null(mcp.Editor);

        await ctx.EditCommand.ExecuteAsync();
        editor = mcp.Editor!;
        editor.Args = "-y other";
        Assert.True(editor.IsSpecChanged);
        Assert.False(editor.CanSave); // фиксированное значение обязано быть введено заново
        editor.Variables[0].Value = "new-key";
        Assert.True(editor.CanSave);
        Assert.Equal("Сохранить (заменить значения)", editor.SaveText);
        await editor.SaveCommand.ExecuteAsync();
        update = PresentationTest.Params(supervisor.LastRequest(Methods.McpUpdate), ProtocolJson.Wire.McpUpdateParams);
        Assert.NotNull(update.Spec);
        Assert.Equal(["-y", "other"], update.Spec!.Args!);
        Assert.Equal("new-key", update.Spec.Env!["CONTEXT7_API_KEY"]);

        await mcp.AddManualCommand.ExecuteAsync();
        editor = mcp.Editor!;
        Assert.Equal(("Сервер вручную", "npx", "КОМАНДА"), (editor.Title, editor.Command, editor.LaunchLabel));
        editor.Name = "fs2";
        editor.Transport = McpTransport.Http;
        Assert.Equal("АДРЕС", editor.LaunchLabel);
        editor.Url = "ftp://bad";
        Assert.False(editor.CanSave);
        editor.Url = "https://mcp.example.com/mcp";
        Assert.True(editor.CanSave);
        await editor.AddVariableCommand.ExecuteAsync();
        editor.Variables[0].Key = "Authorization";
        editor.Variables[0].Value = "Bearer x";
        await editor.SaveCommand.ExecuteAsync();
        var add = PresentationTest.Params(supervisor.Request(Methods.McpAdd), ProtocolJson.Wire.McpAddParams);
        Assert.Equal("fs2", add.Name);
        Assert.Equal((McpTransport.Http, "https://mcp.example.com/mcp"), (add.Spec!.Transport, add.Spec.Url));
        Assert.Equal("Bearer x", add.Spec.Headers!["Authorization"]);

        await fs.RemoveCommand.ExecuteAsync();
        Assert.Equal("""{"id":"m_2"}""", supervisor.Request(Methods.McpRemove).Params!.Value.GetRawText());
        Assert.Equal(2, mcp.Servers.Count);
        Assert.DoesNotContain(mcp.Servers, server => server.Id == "m_2");
    }
}
