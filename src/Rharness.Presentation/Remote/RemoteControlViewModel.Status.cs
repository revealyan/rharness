using System.Collections.ObjectModel;
using Rharness.Protocol;

namespace Rharness.Presentation.Remote;

/// <summary>
/// Статус включённого доступа (<c>remote/status</c>): по открытию диалога, после включения и каждые 5 с, пока диалог открыт
/// (опрос — .Actions). Если доступ уже включён (другая оболочка, переподключение) — диалог открывается сразу в статус;
/// галочки сети — по фактическим адресам.
/// </summary>
public sealed partial class RemoteControlViewModel
{
    private int _connectedCount;

    public ObservableCollection<RemoteClientItemViewModel> Clients { get; } = [];

    public bool HasClients => Clients.Count > 0;

    /// <summary>Число подключённых телефонов из статуса (список может отсутствовать у старого супервизора).</summary>
    public int ConnectedCount
    {
        get => _connectedCount;
        private set
        {
            if (Set(ref _connectedCount, value))
            {
                OnPropertyChanged(nameof(ConnectedText));
            }
        }
    }

    public string ConnectedText => $"Подключено: {ConnectedCount}";

    /// <summary>«2 ч 13 мин» до автовыключения; без TTL — «до выключения».</summary>
    public string RemainingText
    {
        get
        {
            if (ExpiresAt is not { } expires)
            {
                return "до выключения";
            }

            var remaining = expires - DateTime.UtcNow;
            return remaining <= TimeSpan.Zero ? "выключается…" : Formatting.Duration((int)remaining.TotalMilliseconds);
        }
    }

    public async Task RefreshAsync()
    {
        if (!IsSupported)
        {
            return;
        }

        try
        {
            var status = await _api.StatusAsync().ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Error = null;
                Apply(status);
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
        }
    }

    private void Apply(RemoteStatusResult status)
    {
        if (!status.Enabled)
        {
            IsEnabled = false;
            ConnectedCount = 0;
            ReplaceClients([]);
            return;
        }

        var wasEnabled = IsEnabled;
        Port = status.Port ?? 0;
        BindAddress = status.BindAddress ?? string.Empty;
        ExpiresAt = status.ExpiresAt;
        AllowStartActive = status.AllowStart;
        Addresses = status.Addresses ?? [];
        ConnectedCount = status.ConnectedClients;
        ReplaceClients(status.Clients ?? []);
        if (!wasEnabled)
        {
            // включено не из этой формы — галочки сети по факту: слушает все интерфейсы и какие адреса у машины есть
            ScopeThisComputer = BindAddress == "127.0.0.1";
            ScopeLan = !ScopeThisComputer && Addresses.Any(address => address.Kind == RemoteAddressKind.Lan);
            ScopeTailscale = !ScopeThisComputer && Addresses.Any(address => address.Kind == RemoteAddressKind.Tailscale);
            SelectedAddress = PickAddress(Addresses);
            Url = SelectedAddress?.Url ?? status.Url ?? string.Empty;
        }

        IsEnabled = true;
    }

    /// <summary>Строки клиентов — только когда список изменился (тот же не пересобирает ItemsControl, см. <see cref="Addresses"/>).</summary>
    private void ReplaceClients(IReadOnlyList<RemoteClientInfo> clients)
    {
        var current = Clients.Select(client => (client.ClientId, client.ConnectedText)).ToArray();
        var incoming = clients.Select(client => (client.ClientId, Formatting.Time(client.ConnectedAt))).ToArray();
        if (current.SequenceEqual(incoming))
        {
            return;
        }

        Clients.Clear();
        foreach (var client in clients)
        {
            Clients.Add(new RemoteClientItemViewModel(client, RevokeAsync, _dispatcher));
        }

        OnPropertyChanged(nameof(HasClients));
    }
}
