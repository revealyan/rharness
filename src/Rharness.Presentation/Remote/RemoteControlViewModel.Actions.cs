using Rharness.Protocol;

namespace Rharness.Presentation.Remote;

/// <summary>Действия включённого доступа: «Выключить» (<c>remote/disable</c> → форма), «Отозвать» клиента по id и всех (<c>remote/revoke</c>),
/// опрос статуса каждые 5 с, пока диалог открыт (закрытие — стоп).</summary>
public sealed partial class RemoteControlViewModel
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private CancellationTokenSource? _polling;

    private async Task DisableAsync()
    {
        IsBusy = true;
        try
        {
            await _api.DisableAsync().ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Error = null;
                Apply(new RemoteStatusResult(false));
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
        }
        finally
        {
            _dispatcher.Post(() => IsBusy = false);
        }
    }

    /// <summary>Отозвать одного клиента (токен жив) или всех (новый токен — url и QR меняются; статус перечитан).</summary>
    private async Task RevokeAsync(string? clientId)
    {
        IsBusy = true;
        try
        {
            await _api.RevokeAsync(clientId).ConfigureAwait(false);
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
        finally
        {
            _dispatcher.Post(() => IsBusy = false);
        }
    }

    private void StartPolling()
    {
        if (_polling is not null)
        {
            return;
        }

        _polling = new CancellationTokenSource();
        _ = PollAsync(_polling.Token);
    }

    private void StopPolling()
    {
        _polling?.Cancel();
        _polling = null;
    }

    private async Task PollAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(PollInterval, ct).ConfigureAwait(false);
                if (IsOpen)
                {
                    await RefreshAsync().ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // диалог закрыли
        }
    }
}
