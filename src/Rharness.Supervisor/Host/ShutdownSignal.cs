namespace Rharness.Supervisor.Host;

/// <summary>
/// Просьба выйти (R0.8c, <c>supervisor/shutdown</c>): обработчик ставит сигнал, хост перестаёт читать stdin, дожидается
/// незавершённых обработчиков (ответ на сам shutdown уходит первым) и возвращает код из сигнала. Один сигнал на процесс:
/// его знает <see cref="RpcHost"/> и <see cref="SupervisorLifecycle"/>. Повторная просьба игнорируется — побеждает первая.
/// </summary>
public sealed class ShutdownSignal
{
    private readonly TaskCompletionSource<int> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Завершается кодом выхода, когда выход запросили.</summary>
    public Task<int> Completion => _completion.Task;

    public bool IsRequested => _completion.Task.IsCompleted;

    /// <param name="exitCode">Код выхода процесса (0 — корректный выход).</param>
    public void Request(int exitCode) => _completion.TrySetResult(exitCode);
}
