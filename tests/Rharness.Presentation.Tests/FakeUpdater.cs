using Rharness.Presentation.Updates;

namespace Rharness.Presentation.Tests;

/// <summary>
/// Фиктивный обновлятор: что вернёт проверка (<see cref="Next"/>), чем закончится загрузка, сколько раз перезапускали.
/// Прогресс сообщает по <see cref="ProgressReports"/>, между отчётами уступает поток — проверяем, что view-model
/// всё перебрасывает в UI через диспетчер. После успешной загрузки, как Velopack, <see cref="PendingUpdate"/> = скачанное.
/// </summary>
internal sealed class FakeUpdater : IUpdater
{
    public bool IsInstalled { get; set; } = true;

    public string CurrentVersion { get; set; } = "0.1.0";

    public AvailableUpdate? PendingUpdate { get; set; }

    public AvailableUpdate? Next { get; set; }

    public Exception? CheckError { get; set; }

    public Exception? DownloadError { get; set; }

    public int[] ProgressReports { get; set; } = [];

    public int Checks { get; private set; }

    public int Downloads { get; private set; }

    public int Restarts { get; private set; }

    public AvailableUpdate? Downloaded { get; private set; }

    /// <summary>Событие «процесс завершается» — после него view-model ничего больше не делает.</summary>
    public event Action? Exited;

    public async Task<AvailableUpdate?> CheckAsync(CancellationToken ct = default)
    {
        Checks++;
        await Task.Yield();
        if (CheckError is { } error)
        {
            throw error;
        }

        return Next;
    }

    public async Task DownloadAsync(AvailableUpdate update, IProgress<int> progress, CancellationToken ct = default)
    {
        Downloads++;
        Downloaded = update;
        foreach (var percent in ProgressReports)
        {
            progress.Report(percent);
            await Task.Yield();
        }

        if (DownloadError is { } error)
        {
            throw error;
        }

        PendingUpdate = update; // как Velopack: пакет лежит в packages/, UpdatePendingRestart его видит
    }

    public void ApplyAndRestart()
    {
        Restarts++;
        Exited?.Invoke();
    }
}
