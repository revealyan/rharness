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

/// <summary>
/// R0.10b: Remote control в окне — кнопка в рамке только при capability <c>remote.control</c>; диалог: форма (кому, запуск, TTL) →
/// «Включить» → <c>remote/enable</c> → QR (модули кода), адрес, адреса машины, «Подключено: N», клиенты с «Отозвать»,
/// «Выключить» → <c>remote/disable</c> → форма; Esc — закрыть. Снимки r10-remote(-form/-clients).
/// </summary>
public sealed class RemoteControlViewTests : HeadlessTest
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

    [Fact]
    public async Task БезКапабилити_КнопкиВРамкеНет()
    {
        var supervisor = Supervisor(capability: false);
        await using var _ = supervisor;
        await WindowAsync(supervisor, (app, window) =>
        {
            window.UpdateLayout();
            var button = window.Find<Button>(b => b.Name == "Remote");
            Assert.NotNull(button);
            Assert.False(button!.IsEffectivelyVisible);
            Assert.False(app.Shell!.Remote.IsSupported);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Кнопка_Форма_Включение_QR_Адреса_Клиенты_Отзыв_Выключение_Esc()
    {
        var supervisor = Supervisor(capability: true);
        await using var _ = supervisor;
        await WindowAsync(supervisor, async (app, window) =>
        {
            window.UpdateLayout();
            var remote = app.Shell!.Remote;
            Assert.True(remote.IsSupported);
            var button = window.Button(remote.OpenCommand);
            Assert.True(button.IsEffectivelyVisible);
            Assert.False(Overlay(window)!.IsEffectivelyVisible); // диалог закрыт

            window.Click(button);
            Assert.True(remote.IsOpen);
            window.UpdateLayout();
            var view = window.Find<RemoteControlView>()!;
            Assert.True(view.IsFocused); // открыт по клику на кнопку в рамке — фокус перешёл в диалог
            Assert.True(Overlay(view)!.IsEffectivelyVisible);
            Assert.True(view.Find<StackPanel>(panel => panel.Name == "Form")!.IsEffectivelyVisible);
            Assert.False(view.Find<Grid>(grid => grid.Name == "Status")!.IsEffectivelyVisible);
            Assert.NotNull(window.VisibleText("Позволить телефонам"));
            Assert.Equal(3, view.All<CheckBox>().Count(check => check.IsEffectivelyVisible && check.Content is string text && text != "Разрешить запуск сессий с телефона"));
            var allowStart = view.Find<CheckBox>(check => check.Content as string == "Разрешить запуск сессий с телефона")!;
            Assert.False(allowStart.IsChecked); // по умолчанию выкл — решение владельца
            var thisPc = view.Find<CheckBox>(check => check.Content as string == "только этот компьютер")!;
            Assert.True(thisPc.IsChecked);
            var ttl = view.Find<ComboBox>(box => box.Name == "Ttl")!;
            Assert.Equal(3, ttl.ItemCount);
            Assert.Equal("4 часа", ((TtlOption)ttl.SelectedItem!).Title);
            window.Snapshot("r10-remote-form");

            // локальная сеть + Tailscale + 1 час + запуск — как человек в форме
            window.Click(view.Find<CheckBox>(check => check.Content as string == "локальная сеть (Wi-Fi)")!);
            Assert.True(remote.ScopeLan);
            Assert.False(remote.ScopeThisComputer);
            Assert.False(thisPc.IsChecked);
            window.Click(view.Find<CheckBox>(check => check.Content as string == "Tailscale")!);
            window.Click(allowStart);
            Assert.True(remote.AllowStart);
            remote.SelectedTtl = RemoteControlViewModel.TtlOptions[0];
            window.Click(window.Button(remote.EnableCommand));
            await Ui.UntilAsync(() => remote.IsEnabled);
            var parms = JsonSerializer.Deserialize(supervisor.Request(Methods.RemoteEnable).Params ?? RpcMessage.EmptyObject, ProtocolJson.Wire.RemoteEnableParams)!;
            Assert.Equal((true, 60, true), (parms.BindToLan, parms.TtlMinutes, parms.AllowStart));
            Assert.Null(parms.Port); // порт — выбор супервизора
            window.UpdateLayout();

            // статус: QR с модулями, адрес текстом, адреса машины, подключённые, «до выключения»
            Assert.True(view.Find<Grid>(grid => grid.Name == "Status")!.IsEffectivelyVisible);
            Assert.False(view.Find<StackPanel>(panel => panel.Name == "Form")!.IsEffectivelyVisible);
            var qr = view.Find<QrCodeView>(code => code.Name == "Qr")!;
            Assert.True(qr.IsEffectivelyVisible);
            Assert.InRange(qr.ModuleCount, 29, 57); // URL ~65 символов, ECC M → версия 3–5
            Assert.Equal("http://192.168.1.10:7171/#" + Token, remote.Url); // LAN — отмечен
            Assert.Equal("http://192.168.1.10:7171/#" + Token, view.Find<SelectableTextBlock>(block => block.Name == "UrlText")!.Text);
            var addresses = view.Find<ItemsControl>(control => control.Name == "Addresses")!;
            Assert.True(addresses.IsEffectivelyVisible);
            Assert.Equal(2, addresses.All<Button>().Count(b => b.Classes.Contains("address")));
            Assert.NotNull(window.VisibleText("Wi-Fi · 192.168.1.10"));
            Assert.NotNull(window.VisibleText("Tailscale · 100.64.0.5"));
            Assert.NotNull(window.VisibleText("Подключено: 1"));
            var statusLine = window.All<TextBlock>().Where(block => block.IsEffectivelyVisible && block.Classes.Contains("meta")).Select(block => block.Text).ToArray();
            Assert.Contains(statusLine, text => text is not null && text.StartsWith("до выключения 2 ч"));
            Assert.Equal("до выключения " + remote.RemainingText + " · 0.0.0.0:7171 (локальная сеть и Tailscale) · запуск сессий разрешён", statusLine.First(text => text!.StartsWith("до выключения")));
            Assert.NotNull(window.VisibleText("Телефон"));
            Assert.NotNull(window.VisibleText("phone · " + Formatting.Time(new DateTime(2026, 12, 28, 13, 30, 0, DateTimeKind.Utc))));
            window.Snapshot("r10-remote");

            // другой адрес — в QR. Одна находка: опрос статуса каждые 5 с присылал тот же список адресов и пересоздавал контейнеры
            // (клик попадал в отсоединённую кнопку); вторая: рамка фокуса через BorderThickness увеличивала кнопку на 2 px, у границы
            // переноса WrapPanel она прыгала на новую строку между нажатием и отпусканием — клик терялся. Теперь размер неизменен.
            var tailscale = addresses.All<Button>().First(b => b.Classes.Contains("address") && b.Find<TextBlock>(block => block.Text == "Tailscale · 100.64.0.5") is not null);
            Assert.True(tailscale.IsEffectivelyEnabled, "кнопка адреса отключена");
            var heightBefore = tailscale.Bounds.Height;
            window.Click(tailscale);
            Assert.True(tailscale.IsFocused);
            Assert.Equal(heightBefore, tailscale.Bounds.Height); // фокус не меняет размер (ширина растёт на галочку — это контент)
            Assert.Equal("http://100.64.0.5:7171/#" + Token, remote.Url);
            Assert.Equal("http://100.64.0.5:7171/#" + Token, view.Find<SelectableTextBlock>(block => block.Name == "UrlText")!.Text);

            // отозвать клиента → remote/revoke {clientId}
            var revoke = view.Find<Button>(b => b.Content as string == "Отозвать")!;
            window.Click(revoke);
            await supervisor.WaitFor(Methods.RemoteRevoke);
            Assert.Equal("c_a1", JsonSerializer.Deserialize(supervisor.Request(Methods.RemoteRevoke).Params ?? RpcMessage.EmptyObject, ProtocolJson.Wire.RemoteRevokeParams)!.ClientId);

            // «Отозвать» завершился (статус перечитан). Пока команда занята, её кнопка погашена и фокус с неё сброшен (находка:
            // RharnessCommand гасит кнопку на время команды) — Esc поэтому ловим на уровне окна; снова открыть — статус на месте
            // (опрос и открытие читают status), фокус — в диалог
            await Ui.UntilAsync(() => !remote.IsBusy);
            Assert.False(revoke.IsFocused);
            Assert.False(view.IsFocused);
            window.Press(Key.Escape);
            Assert.False(remote.IsOpen);
            Assert.True(button.IsEffectivelyVisible); // кнопка в рамке — снова доступна
            window.Click(button);
            Assert.True(remote.IsOpen);
            Assert.True(view.IsFocused);
            Assert.True(remote.IsEnabled);

            // выключить → remote/disable → форма
            window.Click(window.Button(remote.DisableCommand));
            await Ui.UntilAsync(() => !remote.IsEnabled);
            Assert.Equal(1, supervisor.Count(Methods.RemoteDisable));
            window.UpdateLayout();
            Assert.True(view.Find<StackPanel>(panel => panel.Name == "Form")!.IsEffectivelyVisible);
            window.Press(Key.Escape);
            Assert.False(remote.IsOpen);
        });
    }
}
