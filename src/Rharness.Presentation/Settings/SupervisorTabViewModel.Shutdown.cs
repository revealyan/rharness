using Rharness.Client;

namespace Rharness.Presentation.Settings;

/// <summary>
/// «Завершить супервизор» с inline-подтверждением (<c>supervisor/shutdown</c>: до ответа закрываются сессии, затем процесс выходит
/// с кодом 0 — канал падает, приложение предлагает переподключиться) и «Перезапустить» — выключено: в child-режиме супервизор
/// сам себя не перезапускает, это делает оболочка (features 4.37).
/// </summary>
public sealed partial class SupervisorTabViewModel
{
    private bool _isConfirmingShutdown;
    private string? _shutdownText;

    private void CreateShutdownCommands(IUiDispatcher dispatcher)
    {
        BeginShutdownCommand = new RharnessCommand(() =>
        {
            IsConfirmingShutdown = true;
            return Task.CompletedTask;
        }, () => Status is not null && ShutdownText is null && !IsConfirmingShutdown, dispatcher);
        ConfirmShutdownCommand = new RharnessCommand(ShutdownAsync, () => IsConfirmingShutdown, dispatcher);
        CancelShutdownCommand = new RharnessCommand(() =>
        {
            IsConfirmingShutdown = false;
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        RestartCommand = new RharnessCommand(() => Task.CompletedTask, () => false, dispatcher);
    }

    public bool IsConfirmingShutdown
    {
        get => _isConfirmingShutdown;
        private set
        {
            if (Set(ref _isConfirmingShutdown, value))
            {
                ConfirmShutdownCommand.RaiseCanExecuteChanged(); // кнопка «Завершить» оживает вместе с подтверждением
                BeginShutdownCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>«Супервизор завершается: закрыто сессий — N, код выхода 0. Переподключитесь на главной.»</summary>
    public string? ShutdownText
    {
        get => _shutdownText;
        private set
        {
            if (Set(ref _shutdownText, value))
            {
                BeginShutdownCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public const string ShutdownPrompt = "Завершить супервизор? Живые сессии закроются (kill-tree), канал упадёт — приложение предложит переподключиться.";

    public const string RestartHint = "В режиме «потомок» супервизор не перезапускает сам себя: закройте и откройте приложение (standalone — с remote control).";

    public RharnessCommand BeginShutdownCommand { get; private set; } = null!;

    public RharnessCommand ConfirmShutdownCommand { get; private set; } = null!;

    public RharnessCommand CancelShutdownCommand { get; private set; } = null!;

    /// <summary>Недоступна в child-режиме — подпись <see cref="RestartHint"/>.</summary>
    public RharnessCommand RestartCommand { get; private set; } = null!;

    /// <summary>После ответа супервизор выходит с кодом 0 — канал закрывается, приложение видит то же, что после EOF на stdin.</summary>
    public async Task ShutdownAsync()
    {
        try
        {
            var result = await _client.Lifecycle.ShutdownAsync().ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                IsConfirmingShutdown = false;
                ShutdownText = $"Супервизор завершается: закрыто сессий — {result.ClosedSessions}, код выхода {result.ExitCode}. Переподключитесь на главной.";
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                IsConfirmingShutdown = false;
                Fail(e);
            });
        }
    }
}
