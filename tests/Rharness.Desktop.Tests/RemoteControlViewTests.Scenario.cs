using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Rharness.Client;
using Rharness.Desktop.Controls;
using Rharness.Desktop.Views;
using Rharness.Presentation;
using Rharness.Presentation.Remote;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Фиктивный супервизор с capability remote.control и динамическим флагом «доступ включён»; заготовки ответов.</summary>
public sealed partial class RemoteControlViewTests : HeadlessTest
{
    private const string Token = "k" + "9xQ2mZ4vT7pL0aW3eR6yU1iO5nB8cHsD"; // 43 символа base64url-подобного токена

    private const string Enabled =
        """{"enabled":true,"transport":"lan","url":"http://192.168.1.10:7171/#%TOKEN%","token":"%TOKEN%","connectedClients":1,"port":7171,"bindAddress":"0.0.0.0","expiresAt":"%EXPIRES%","allowStart":true,"addresses":[{"ip":"192.168.1.10","kind":"lan","url":"http://192.168.1.10:7171/#%TOKEN%"},{"ip":"100.64.0.5","kind":"tailscale","url":"http://100.64.0.5:7171/#%TOKEN%"}],"clients":[{"clientId":"c_a1","name":"phone","connectedAt":"2026-12-28T13:30:00.000Z"}]}""";

    private static FakeSupervisor Supervisor(bool capability) => SessionScenario.Supervisor(fake =>
    {
        if (capability)
        {
            fake.On(Methods.Initialize, r => RpcMessage.Success(r.Id!.Value, Element("""{"protocolVersion":"1","supervisorVersion":"0.7.0","encoding":"json","capabilities":["harnesses.install","accounts.login","env.detect","approval.interactive","remote.control"]}""")));
        }

        var enabled = false;
        fake.On(Methods.RemoteStatus, r => RpcMessage.Success(r.Id!.Value, Element(enabled ? Enabled.Replace("%TOKEN%", Token).Replace("%EXPIRES%", Expires) : """{"enabled":false,"connectedClients":0}""")));
        fake.On(Methods.RemoteEnable, r =>
        {
            enabled = true;
            return RpcMessage.Success(r.Id!.Value, Element("""{"url":"http://192.168.1.10:7171/#%TOKEN%","token":"%TOKEN%","expiresAt":"%EXPIRES%","port":7171,"bindAddress":"0.0.0.0","allowStart":true,"addresses":[{"ip":"192.168.1.10","kind":"lan","url":"http://192.168.1.10:7171/#%TOKEN%"},{"ip":"100.64.0.5","kind":"tailscale","url":"http://100.64.0.5:7171/#%TOKEN%"}]}""".Replace("%TOKEN%", Token).Replace("%EXPIRES%", Expires)));
        });
        fake.On(Methods.RemoteDisable, r =>
        {
            enabled = false;
            return RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject);
        });
        fake.On(Methods.RemoteRevoke, r => RpcMessage.Success(r.Id!.Value, RpcMessage.EmptyObject));
    });

    /// <summary>Срок действия в фейке: +2 ч 13 мин от сейчас — «до выключения 2 ч 13 мин».</summary>
    private static readonly string Expires = DateTime.UtcNow.AddHours(2).AddMinutes(13).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);

    private static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement.Clone();

    /// <summary>Затемняющая подложка диалога (сам UserControl всегда виден — скрыта его Panel).</summary>
    private static Panel? Overlay(Visual root) => root.Find<Panel>(panel => panel.Name == "Overlay");
}
