using Rharness.Client;
using Rharness.Presentation.Notifications;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// «Перенести в новую сессию» (features 7.3; супервизор — R0.5c <c>session/handoff</c>, оболочка — R0.4): из меню строки
/// сайдбара (<see cref="HandoffCommand"/>) или из меню «⋯» шапки открытой (<see cref="SessionViewModel.HandoffCommand"/>
/// → <see cref="OnHandoffRequested"/>). Перенос занимает до 2 минут (ход-саммари харнеса) — на это время команда занята;
/// новая сессия появляется в списке (<c>parentId</c> = старая) и открывается; ошибка — тостом.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>«Перенести в новую сессию» в меню строки сайдбара (параметр — строка).</summary>
    public ParameterCommand<SessionListItemViewModel> HandoffCommand { get; private set; } = null!;

    /// <summary>Перенос идёт (живой саммари — до 2 минут): команда занята, повторный клик не уходит.</summary>
    public bool IsHandoffRunning
    {
        get => _isHandoffRunning;
        private set
        {
            if (Set(ref _isHandoffRunning, value))
            {
                HandoffCommand.RaiseCanExecuteChanged();
            }
        }
    }

    private bool _isHandoffRunning;

    private void InitHandoffCommand()
    {
        HandoffCommand = new ParameterCommand<SessionListItemViewModel>(item => _ = HandoffAsync(item.SessionId), item => !IsHandoffRunning);
    }

    private void OnHandoffRequested(SessionViewModel session)
    {
        if (session.SessionId is { } id)
        {
            _ = HandoffAsync(id);
        }
    }

    /// <summary><c>session/handoff</c> → обновить список → открыть новую. Ошибки: SESSION_BUSY (ход идёт — сначала прервать) — текстом в тосте.</summary>
    public async Task HandoffAsync(string sessionId)
    {
        if (IsHandoffRunning)
        {
            return;
        }

        _dispatcher.Post(() => IsHandoffRunning = true);
        try
        {
            var start = await _client.Sessions.HandoffAsync(sessionId).ConfigureAwait(false);
            await RefreshAsync().ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                if (_items.TryGetValue(start.SessionId, out var item))
                {
                    Open(item);
                }
            });
        }
        catch (Exception e)
        {
            var text = e is RpcException { Code: (int)RpcErrorCode.SessionBusy }
                ? "Ход ещё идёт — прервите его и перенесите снова."
                : "Не удалось перенести: " + ErrorText.Describe(e);
            _dispatcher.Post(() => Notification?.Invoke(text));
        }
        finally
        {
            _dispatcher.Post(() => IsHandoffRunning = false);
        }
    }
}
