using Rharness.Client;
using Rharness.Presentation.Remote;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>Фейк <see cref="IRemoteApi"/>: помнит вызовы, отвечает настроенным результатом или ошибкой; статус — как у супервизора.</summary>
internal sealed class FakeRemoteApi : IRemoteApi
{
    public RemoteStatusResult Status { get; set; } = new(false);

    public Exception? Error { get; set; }

    public List<RemoteClientInfo> Clients { get; set; } = [];

    public List<(int? Port, bool BindToLan, int? Ttl, bool AllowStart)> Enables { get; } = [];

    public List<string?> RevokeIds { get; } = [];

    public int Disables { get; private set; }

    public RemoteAddress[] Addresses { get; set; } =
    [
        new("192.168.1.10", RemoteAddressKind.Lan, "http://192.168.1.10:7171/#tok"),
        new("100.64.0.5", RemoteAddressKind.Tailscale, "http://100.64.0.5:7171/#tok"),
    ];

    public DateTime? ExpiresAt { get; set; } = DateTime.UtcNow.AddHours(2).AddMinutes(13);

    public Task<RemoteStatusResult> StatusAsync(CancellationToken ct = default) => Task.FromResult(Status);

    public Task<RemoteEnableResult> EnableAsync(int? port = null, bool bindToLan = false, int? ttlMinutes = null, bool allowStart = false, CancellationToken ct = default)
    {
        Enables.Add((port, bindToLan, ttlMinutes, allowStart));
        if (Error is { } error)
        {
            throw error;
        }

        var addresses = bindToLan ? Addresses : [];
        var result = new RemoteEnableResult(addresses.FirstOrDefault()?.Url ?? "http://127.0.0.1:7171/#tok", "tok", ExpiresAt, 7171, bindToLan ? "0.0.0.0" : "127.0.0.1", allowStart, addresses);
        Status = new RemoteStatusResult(true, RemoteTransport.Lan, result.Url, "tok", Clients.Count, 7171, result.BindAddress, ExpiresAt, allowStart, addresses, Clients);
        return Task.FromResult(result);
    }

    public Task<EmptyResult> DisableAsync(CancellationToken ct = default)
    {
        Disables++;
        Status = new RemoteStatusResult(false);
        return Task.FromResult(new EmptyResult());
    }

    public Task<EmptyResult> RevokeAsync(string? clientId = null, CancellationToken ct = default)
    {
        RevokeIds.Add(clientId);
        if (clientId is { } id)
        {
            Clients.RemoveAll(client => client.ClientId == id);
        }
        else
        {
            Clients.Clear();
        }

        Status = Status with { ConnectedClients = Clients.Count, Clients = Clients.ToArray() };
        return Task.FromResult(new EmptyResult());
    }
}

/// <summary>
/// R0.10b: диалог Remote control — форма (кому, запуск сессий, TTL) → <c>enable</c> → url/адреса/QR-адрес, статус с клиентами
/// и сроком, «Отозвать» по id и всех, «Выключить» → форма; без capability ничего не спрашивает; ошибка включения — текстом.
/// </summary>
public class RemoteControlViewModelTests
{
    private static RemoteControlViewModel Create(FakeRemoteApi api)
    {
        var vm = new RemoteControlViewModel(api, SynchronousDispatcher.Instance) { IsSupported = true };
        api.Clients = [new RemoteClientInfo("c_1", "phone", DateTime.UtcNow.AddMinutes(-5))];
        return vm;
    }

    [Fact]
    public async Task Включение_ВСеть_Адреса_QR_Срок_Клиенты_Отзыв_Выключение()
    {
        var api = new FakeRemoteApi();
        var vm = Create(api);
        Assert.True(vm.ShowForm);
        Assert.False(vm.ShowStatus);
        Assert.True(vm.OpenCommand.CanExecute);
        Assert.Equal((true, false, false, false, 240), (vm.ScopeThisComputer, vm.ScopeLan, vm.ScopeTailscale, vm.AllowStart, vm.SelectedTtl.Minutes)); // по умолчанию: только этот компьютер, запуск выкл, 4 часа

        await vm.OpenCommand.ExecuteAsync();
        Assert.True(vm.IsOpen);
        Assert.False(vm.IsEnabled); // статус: выключен — форма
        Assert.True(vm.EnableCommand.CanExecute);

        vm.ScopeLan = true;
        Assert.Equal((false, true), (vm.ScopeThisComputer, vm.BindToLan)); // «только этот компьютер» снимается
        vm.SelectedTtl = RemoteControlViewModel.TtlOptions[0];
        vm.AllowStart = true;
        await vm.EnableCommand.ExecuteAsync();
        Assert.Equal([(null, true, 60, true)], api.Enables);
        Assert.True(vm.IsEnabled);
        Assert.True(vm.ShowStatus);
        Assert.Null(vm.Error);
        Assert.Equal(("0.0.0.0:7171", true, true, 2), (vm.EndpointText, vm.AllowStartActive, vm.HasAddresses, vm.Addresses.Length));
        Assert.Equal("http://192.168.1.10:7171/#tok", vm.Url); // QR — LAN-адрес (отмечен)
        Assert.Equal("Подключено: 1", vm.ConnectedText);
        var client = Assert.Single(vm.Clients);
        Assert.Equal(("c_1", "phone", "Телефон"), (client.ClientId, client.Name, client.Title));
        Assert.StartsWith("2 ч 1", vm.RemainingText); // до выключения «2 ч 13 мин»
        Assert.Equal("локальная сеть и Tailscale", vm.ScopeText);

        vm.SelectedAddress = vm.Addresses[1];
        Assert.Equal("http://100.64.0.5:7171/#tok", vm.Url); // Tailscale-адрес в QR

        await client.RevokeCommand.ExecuteAsync();
        Assert.Equal(["c_1"], api.RevokeIds);
        Assert.Empty(vm.Clients);
        Assert.Equal("Подключено: 0", vm.ConnectedText);
        await vm.RevokeAllCommand.ExecuteAsync();
        Assert.Null(api.RevokeIds[^1]);

        vm.MarkCopied();
        Assert.True(vm.IsCopied);

        await vm.DisableCommand.ExecuteAsync();
        Assert.Equal(1, api.Disables);
        Assert.False(vm.IsEnabled);
        Assert.True(vm.ShowForm);
        Assert.True(vm.EnableCommand.CanExecute);
        vm.Close();
        Assert.False(vm.IsOpen);
    }

    [Fact]
    public async Task ТолькоЭтотКомпьютер_БезАдресов_Ошибка_Текстом()
    {
        var api = new FakeRemoteApi();
        var vm = Create(api);
        await vm.EnableCommand.ExecuteAsync();
        Assert.Equal([(null, false, 240, false)], api.Enables); // bindToLan false, TTL по умолчанию супервизора, запуск выкл
        Assert.Equal(("http://127.0.0.1:7171/#tok", false), (vm.Url, vm.HasAddresses));
        Assert.Null(vm.SelectedAddress);
        Assert.Equal("только этот компьютер", vm.ScopeText);

        await vm.DisableCommand.ExecuteAsync();
        api.Error = new InvalidOperationException("listen failed");
        await vm.EnableCommand.ExecuteAsync();
        Assert.False(vm.IsEnabled);
        Assert.NotNull(vm.Error);
        Assert.True(vm.EnableCommand.CanExecute); // busy снят — можно повторить
    }

    [Fact]
    public async Task БезКапабилити_КнопкаНедоступна_СупервизорНеСпрашивается()
    {
        var api = new FakeRemoteApi { Status = new RemoteStatusResult(true, RemoteTransport.Lan, "http://x/#t", "t", 1, 7171, "0.0.0.0") };
        var vm = new RemoteControlViewModel(api, SynchronousDispatcher.Instance);
        Assert.False(vm.OpenCommand.CanExecute);
        await vm.RefreshAsync();
        Assert.False(vm.IsEnabled); // статус не применялся
        vm.IsSupported = true;
        Assert.True(vm.OpenCommand.CanExecute);
    }

    [Fact]
    public async Task ОткрытоКогдаУжеВключено_Статус_ГалочкиПоАдресу()
    {
        var api = new FakeRemoteApi
        {
            Status = new RemoteStatusResult(true, RemoteTransport.Lan, "http://192.168.1.10:7171/#tok", "tok", 2, 7171, "0.0.0.0", null, false,
                [new("192.168.1.10", RemoteAddressKind.Lan, "http://192.168.1.10:7171/#tok"), new("100.64.0.5", RemoteAddressKind.Tailscale, "http://100.64.0.5:7171/#tok")],
                [new("c_a", "phone", DateTime.UtcNow.AddMinutes(-1)), new("c_b", "phone", DateTime.UtcNow.AddMinutes(-2))]),
        };
        var vm = new RemoteControlViewModel(api, SynchronousDispatcher.Instance) { IsSupported = true };
        await vm.OpenCommand.ExecuteAsync();
        Assert.True(vm.IsEnabled); // включено не из этой формы — сразу статус
        Assert.Equal((true, true, false), (vm.ScopeLan, vm.ScopeTailscale, vm.ScopeThisComputer)); // слушает все интерфейсы, у машины есть оба адреса
        Assert.Equal("http://192.168.1.10:7171/#tok", vm.Url);
        Assert.Equal("до выключения", vm.RemainingText); // без TTL
        Assert.Equal(2, vm.Clients.Count);
        Assert.Equal("phone · " + Formatting.Time(api.Status.Clients![1].ConnectedAt), vm.Clients[1].Subtitle);
    }

    private const string HandshakeRemote =
        """{"protocolVersion":"1","supervisorVersion":"0.7.0","encoding":"json","capabilities":["harnesses.install","accounts.login","env.detect","approval.interactive","remote.control"]}""";

    [Fact]
    public async Task Shell_КнопкаПоКапабилити_ПараметрыВключенияНаПроводе_Выключение()
    {
        var enabled = false; // как у супервизора: статус отражает включение
        await using var supervisor = new FakeSupervisor(s =>
        {
            s.On(Methods.Initialize, r => RpcMessage.Success(r.Id!.Value, PresentationTest.Element(HandshakeRemote)));
            s.On(Methods.RemoteStatus, r => FakeSupervisor.Ok(r, enabled
                ? """{"enabled":true,"transport":"lan","url":"http://192.168.1.10:7171/#tok","token":"tok","connectedClients":0,"port":7171,"bindAddress":"0.0.0.0","allowStart":true,"addresses":[{"ip":"192.168.1.10","kind":"lan","url":"http://192.168.1.10:7171/#tok"}],"clients":[]}"""
                : """{"enabled":false,"connectedClients":0}"""));
            s.On(Methods.RemoteEnable, r =>
            {
                enabled = true;
                return FakeSupervisor.Ok(r, """{"url":"http://192.168.1.10:7171/#tok","token":"tok","expiresAt":null,"port":7171,"bindAddress":"0.0.0.0","allowStart":true,"addresses":[{"ip":"192.168.1.10","kind":"lan","url":"http://192.168.1.10:7171/#tok"}]}""");
            });
            s.On(Methods.RemoteDisable, r =>
            {
                enabled = false;
                return FakeSupervisor.Ok(r, "{}");
            });
        });
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var remote = app.Shell!.Remote;
        Assert.True(remote.IsSupported); // capability remote.control в handshake
        remote.ScopeTailscale = true;
        remote.SelectedTtl = RemoteControlViewModel.TtlOptions[2];
        remote.AllowStart = true;
        await remote.OpenCommand.ExecuteAsync();
        Assert.Equal(1, supervisor.Count(Methods.RemoteStatus));
        await remote.EnableCommand.ExecuteAsync();
        var parms = PresentationTest.Params(supervisor.Request(Methods.RemoteEnable), ProtocolJson.Wire.RemoteEnableParams);
        Assert.Equal(new RemoteEnableParams(null, true, 0, true), parms); // порт — выбор супервизора, в сеть, до выключения, запуск разрешён
        Assert.True(remote.IsEnabled);
        Assert.Equal(("http://192.168.1.10:7171/#tok", "до выключения", "0.0.0.0:7171"), (remote.Url, remote.RemainingText, remote.EndpointText));
        Assert.Equal(2, supervisor.Count(Methods.RemoteStatus)); // статус перечитан после включения
        await remote.DisableCommand.ExecuteAsync();
        Assert.False(remote.IsEnabled);
        Assert.Equal("{}", supervisor.Request(Methods.RemoteDisable).Params?.GetRawText()); // params пустые

        await using var plain = new FakeSupervisor();
        await using var app2 = await PresentationTest.ConnectAsync(plain);
        Assert.False(app2.Shell!.Remote.IsSupported); // старый супервизор без remote.control — кнопки нет
    }
}
