using Rharness.Protocol;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Прогресс установщика → уведомления <c>harnesses/installProgress</c> (docs/protocol.md, раздел 4). Синхронный:
/// каждый отчёт сразу пишется в канал в порядке поступления — установка идёт одной задачей, очередь не нужна.
/// Шаги ядра → фазы канала: DownloadRuntime → download (с байтами); UnpackRuntime → unpack, а перед ним — verify:
/// ядро проверяет контрольную сумму молча между концом загрузки и распаковкой, значит к первому отчёту распаковки
/// сумма уже совпала; InstallPackage и Ready → runtime с текстом ядра (Ready — «готово»: версия установлена).
/// Ошибка канала отчёт не роняет: канал закрыт — результат установки всё равно некому доставить.
/// </summary>
public sealed class ChannelProgress(string harness, OutboundCalls outbound) : IProgress<InstallProgress>
{
    private bool _verifySent;

    public void Report(InstallProgress value)
    {
        try
        {
            if (value.Step == InstallStep.UnpackRuntime && !_verifySent)
            {
                _verifySent = true;
                Notify(new InstallProgressNotification(harness, InstallPhase.Verify));
            }

            Notify(ToNotification(value));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // канал закрыт — прогресс некому доставить
        }
    }

    private InstallProgressNotification ToNotification(InstallProgress progress) => progress.Step switch
    {
        InstallStep.DownloadRuntime => new(harness, InstallPhase.Download, progress.ReceivedBytes, progress.TotalBytes, progress.Message),
        InstallStep.UnpackRuntime => new(harness, InstallPhase.Unpack, Message: progress.Message),
        InstallStep.InstallPackage => new(harness, InstallPhase.Runtime, Message: progress.Message),
        _ => new(harness, InstallPhase.Runtime, Message: progress.Message),
    };

    /// <summary>Пишем sync-но: следующего отчёта не будет, пока этот кадр не в потоке — порядок не меняется.</summary>
    private void Notify(InstallProgressNotification notification) =>
        outbound.NotifyInstallProgressAsync(notification, CancellationToken.None).GetAwaiter().GetResult();
}
