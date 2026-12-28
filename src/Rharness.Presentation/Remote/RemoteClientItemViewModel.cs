using Rharness.Protocol;

namespace Rharness.Presentation.Remote;

/// <summary>Строка подключённого телефона в диалоге: имя из handshake, время подключения, «Отозвать» (<c>remote/revoke {clientId}</c>).</summary>
public sealed class RemoteClientItemViewModel : ViewModelBase
{
    public RemoteClientItemViewModel(RemoteClientInfo info, Func<string?, Task> revoke, IUiDispatcher dispatcher)
    {
        ClientId = info.ClientId;
        Name = info.Name;
        ConnectedText = Formatting.Time(info.ConnectedAt);
        RevokeCommand = new RharnessCommand(() => revoke(ClientId), dispatcher: dispatcher);
    }

    public string ClientId { get; }

    /// <summary>Имя клиента из handshake (страница супервизора представляется «phone»).</summary>
    public string Name { get; }

    /// <summary>«14:05» — когда подключился.</summary>
    public string ConnectedText { get; }

    public string Title => "Телефон";

    public string Subtitle => $"{Name} · {ConnectedText}";

    public RharnessCommand RevokeCommand { get; }
}
