using System.Text.Json;
using Avalonia.Controls;
using Rharness.Desktop.Views.Settings;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>R0.8d: настройки · MCP — реестр по заходу на вкладку, установка без секретов и с формой значений, вкл/выкл, «Изменить», «Добавить вручную»; снимки r08-settings-mcp*.</summary>
public sealed partial class SettingsViewTests
{
    [Fact]
    public async Task R08_Mcp_registry_install_secret_form_toggle_edit_manual()
    {
        var supervisor = new FakeSupervisor(fake =>
        {
            HandshakeR08(fake);
            fake.On(Methods.McpRegistry, FakeSupervisor.McpRegistryContext7);
            fake.On(Methods.McpAdd, request =>
            {
                var parms = JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, ProtocolJson.Wire.McpAddParams)!;
                var spec = parms.Spec;
                var info = new McpServerInfo("m_" + parms.Name, parms.Name, spec?.Transport ?? McpTransport.Stdio, true, spec is null ? McpSource.Registry : McpSource.Manual,
                    spec?.Command ?? "npx", spec?.Args ?? ["-y", parms.Name], spec?.Env ?? (parms.Env is null ? null : new Dictionary<string, string>(parms.Env)), spec?.Url, spec?.Headers);
                return RpcMessage.Success(request.Id!.Value, JsonSerializer.SerializeToElement(info, ProtocolJson.Wire.McpServerInfo));
            });
            fake.On(Methods.McpToggle, request =>
            {
                var parms = JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, ProtocolJson.Wire.McpToggleParams)!;
                return RpcMessage.Success(request.Id!.Value, JsonSerializer.SerializeToElement(new McpServerInfo(parms.Id, "context7", McpTransport.Stdio, parms.Enabled == true, McpSource.Registry, "npx", ["-y", "@upstash/context7-mcp@1.0.25"]), ProtocolJson.Wire.McpServerInfo));
            });
        });
        await using var _ = supervisor;
        await SettingsAsync(supervisor, async (app, window) =>
        {
            var mcp = app.Settings!.Mcp;
            await app.OpenSettings(mcp); // заход на вкладку — реестр сам
            await Ui.UntilAsync(() => mcp.IsRegistryLoaded && !mcp.IsRegistryBusy);
            window.UpdateLayout();
            Assert.True(window.Find<McpTabView>()!.IsEffectivelyVisible);
            Assert.Equal("MCP", app.Settings.SelectedTab!.Title);
            Assert.NotNull(window.VisibleText("Context7"));
            Assert.NotNull(window.VisibleText("io.github.upstash/context7"));
            Assert.NotNull(window.VisibleText("npm · npx -y @upstash/context7-mcp@1.0.25"));
            Assert.NotNull(window.VisibleText("Найдено: 2 сервера · популярное"));
            Assert.NotNull(window.VisibleText("Серверов нет — установите из реестра слева или добавьте команду/адрес вручную."));

            // Filesystem — без секретов, ставится сразу
            var filesystem = mcp.Registry[1];
            Assert.Equal("Установить", filesystem.InstallText);
            window.Click(window.Button(mcp.InstallCommand, filesystem));
            await Ui.UntilAsync(() => mcp.Servers.Count == 1 && filesystem.IsInstalled);
            await Ui.Flush();
            window.UpdateLayout();
            Assert.Equal(1, supervisor.Count(Methods.McpAdd));
            Assert.NotNull(window.VisibleText("установлен"));
            Assert.NotNull(window.VisibleText("npx -y server-filesystem")); // имя — последний сегмент id

            // Context7 — ждёт CONTEXT7_API_KEY: «Установить…» → форма значений
            var context7 = mcp.Registry[0];
            Assert.Equal("Установить…", context7.InstallText);
            window.Click(window.Button(mcp.InstallCommand, context7));
            await Ui.Flush();
            window.UpdateLayout();
            Assert.True(mcp.IsSecretFormOpen);
            Assert.True(window.Find<McpSecretFormView>()!.IsEffectivelyVisible);
            Assert.NotNull(window.VisibleText("Установить «Context7»"));
            Assert.NotNull(window.VisibleText("CONTEXT7_API_KEY"));
            window.Snapshot("r08-settings-mcp-secret");
            mcp.SecretForm!.Fields[0].Value = "ctx-key-123456";
            await Ui.Flush();
            window.Click(window.Button(mcp.SecretForm!.ConfirmCommand));
            await Ui.UntilAsync(() => mcp.Servers.Count == 2 && !mcp.IsSecretFormOpen);
            await Ui.Flush();
            window.UpdateLayout();
            Assert.Equal(2, supervisor.Count(Methods.McpAdd));
            Assert.NotNull(window.VisibleText("CONTEXT7_API_KEY = ctx-key-123456")); // фиктивный супервизор не маскирует

            // вкл/выкл
            var ctx = mcp.Servers[1];
            Assert.Equal("context7", ctx.Name);
            window.Click(window.Button(ctx.ToggleCommand));
            await Ui.UntilAsync(() => !ctx.IsEnabled && !ctx.IsBusy);
            await Ui.Flush();
            window.UpdateLayout();
            Assert.Equal(1, supervisor.Count(Methods.McpToggle));
            Assert.NotNull(window.VisibleText("Включить")); // выключен — кнопка предлагает включить
            Assert.NotNull(window.VisibleText("выключен"));
            window.Snapshot("r08-settings-mcp");

            // «Изменить» → форма правки; «Отмена»
            window.Click(window.Button(ctx.EditCommand));
            await Ui.Flush();
            window.UpdateLayout();
            Assert.True(window.Find<McpEditorView>()!.IsEffectivelyVisible);
            Assert.NotNull(window.VisibleText("Сервер «context7»"));
            window.Snapshot("r08-settings-mcp-editor");
            window.Click(window.Button(mcp.Editor!.CancelCommand));
            await Ui.Flush();
            Assert.Null(mcp.Editor);

            // «Добавить вручную» → пустая форма
            window.Click(window.Button(mcp.AddManualCommand));
            await Ui.Flush();
            window.UpdateLayout();
            Assert.True(window.Find<McpEditorView>()!.IsEffectivelyVisible);
            Assert.NotNull(window.VisibleText("Сервер вручную"));
            Assert.NotNull(window.VisibleText("КОМАНДА"));
            mcp.Editor!.Transport = McpTransport.Http;
            await Ui.Flush();
            window.UpdateLayout();
            Assert.NotNull(window.VisibleText("АДРЕС"));
            window.Click(window.Button(mcp.Editor.CancelCommand));
            await Ui.Flush();
            Assert.Null(mcp.Editor);
        });
    }
}
