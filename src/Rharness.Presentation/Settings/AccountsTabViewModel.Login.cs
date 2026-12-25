using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// «Войти через провайдера» (feature 1.4): <c>accounts/login</c> отвечает сразу (родное окно логина в отдельном
/// терминале), окончание — уведомлением <c>accounts/loginFinished</c> (<see cref="OnLoginFinished"/>, его подаёт App).
/// После успешного входа — detect снова. Ждём до 15 минут: человек может отойти.
/// </summary>
public sealed partial class AccountsTabViewModel
{
    private static readonly TimeSpan LoginWait = TimeSpan.FromMinutes(15);
    private TaskCompletionSource<LoginFinishedNotification>? _loginWaiter;
    private string? _loginHarness;
    private bool _isLoggingIn;
    private string? _loginStatusText;

    /// <summary>Каталог харнесов после Refresh/Detect — логин открываем для первого (в сборке 1 — claude).</summary>
    private IReadOnlyList<CatalogEntry> Catalog { get; set; } = [];

    public bool IsLoggingIn
    {
        get => _isLoggingIn;
        private set
        {
            if (Set(ref _isLoggingIn, value))
            {
                LoginCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>«Открыто окно входа — завершите вход в нём» · «Вход выполнен» · «Окно входа закрыто без входа».</summary>
    public string? LoginStatusText
    {
        get => _loginStatusText;
        private set => Set(ref _loginStatusText, value);
    }

    public async Task LoginAsync()
    {
        var harness = Catalog.FirstOrDefault()?.Name ?? "claude";
        IsLoggingIn = true;
        Error = null;
        LoginStatusText = "Открыто окно входа — завершите вход в нём";
        var waiter = new TaskCompletionSource<LoginFinishedNotification>(TaskCreationOptions.RunContinuationsAsynchronously);
        _loginWaiter = waiter;
        _loginHarness = harness;
        try
        {
            await _client.Accounts.LoginAsync(harness).ConfigureAwait(false);
            var finished = await waiter.Task.WaitAsync(LoginWait).ConfigureAwait(false);
            if (finished.Outcome == LoginOutcome.LoggedIn)
            {
                await DetectAsync().ConfigureAwait(false);
                _dispatcher.Post(() => LoginStatusText = "Вход выполнен");
            }
            else
            {
                _dispatcher.Post(() => LoginStatusText = Outcome(finished));
            }
        }
        catch (TimeoutException)
        {
            _dispatcher.Post(() => LoginStatusText = "Вход не завершён за 15 минут — окно можно закрыть");
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
        finally
        {
            _dispatcher.Post(() =>
            {
                IsLoggingIn = false;
                _loginWaiter = null;
                RaiseChanged();
            });
        }
    }

    /// <summary>Уведомление <c>accounts/loginFinished</c> (App перебросил в UI-поток); чужой харнес игнорируется.</summary>
    public void OnLoginFinished(LoginFinishedNotification notification)
    {
        if (_loginWaiter is null || notification.Harness != _loginHarness)
        {
            return;
        }

        _loginWaiter.TrySetResult(notification);
    }

    private static string Outcome(LoginFinishedNotification finished) => finished.Outcome switch
    {
        LoginOutcome.Cancelled => "Окно входа закрыто без входа",
        _ => "Вход не удался" + (finished.Detail is { } detail ? ": " + detail : string.Empty),
    };
}
