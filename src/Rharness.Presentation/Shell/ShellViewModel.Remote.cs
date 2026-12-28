using Rharness.Client;
using Rharness.Presentation.Remote;

namespace Rharness.Presentation.Shell;

/// <summary>Remote control (R0.10b): доступ с телефону к сессиям этой машины — уровень супервизора, не сессии, поэтому живёт на главной.</summary>
public sealed partial class ShellViewModel
{
    /// <summary>
    /// Диалог Remote control: кнопка — в рамке окна (Desktop), видна только при capability <c>remote.control</c> в handshake
    /// (<see cref="RemoteControlViewModel.IsSupported"/>); без неё супервизор отвечает NOT_SUPPORTED.
    /// </summary>
    public RemoteControlViewModel Remote { get; }

    private RemoteControlViewModel CreateRemote(SupervisorClient client, IUiDispatcher dispatcher) =>
        new(client.Remote, dispatcher)
        {
            IsSupported = client.Supervisor?.Capabilities.Contains("remote.control") == true,
        };
}
