using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// «Установить» (feature 2.2) с прогрессом. Прогресс 0→100 по фазам (? решение дочки: загрузка 0–89 % по байтам,
/// проверка 90, распаковка 95, приватная среда 99, готово 100; размер неизвестен — только фаза); <c>message</c>
/// уведомления и текст ошибки установки (сеть, зеркало, checksum) — как есть.
/// </summary>
public sealed partial class HarnessItemViewModel
{
    private bool _isInstalling;
    private int? _progressPercent;
    private string _phaseText = string.Empty;
    private string? _progressMessage;
    private string? _error;

    public bool IsInstalling
    {
        get => _isInstalling;
        private set
        {
            if (Set(ref _isInstalling, value))
            {
                OnPropertyChanged(nameof(CanInstall));
                InstallCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public int? ProgressPercent
    {
        get => _progressPercent;
        private set
        {
            if (Set(ref _progressPercent, value))
            {
                OnPropertyChanged(nameof(ProgressText));
            }
        }
    }

    public string PhaseText
    {
        get => _phaseText;
        private set
        {
            if (Set(ref _phaseText, value))
            {
                OnPropertyChanged(nameof(ProgressText));
            }
        }
    }

    /// <summary>Сырой текст из уведомления (зеркало, checksum) — как есть.</summary>
    public string? ProgressMessage
    {
        get => _progressMessage;
        private set => Set(ref _progressMessage, value);
    }

    /// <summary>Текст ошибки установки; null — не падала.</summary>
    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    public bool CanInstall => !IsInstalling && State != HarnessState.Installed;

    /// <summary>«загрузка · 45%» · «распаковка».</summary>
    public string ProgressText => ProgressPercent is { } percent ? $"{PhaseText} · {percent}%" : PhaseText;

    internal void BeginInstall()
    {
        IsInstalling = true;
        Error = null;
        ProgressPercent = 0;
        PhaseText = "подготовка";
        ProgressMessage = null;
    }

    internal void Report(InstallProgressNotification notification)
    {
        ProgressPercent = notification.Phase switch
        {
            InstallPhase.Download => notification.ReceivedBytes is { } received && notification.TotalBytes is { } total && total > 0
                ? (int)Math.Clamp((double)received / total * 90, 0, 89)
                : null,
            InstallPhase.Verify => 90,
            InstallPhase.Unpack => 95,
            _ => 99,
        };
        PhaseText = notification.Phase switch
        {
            InstallPhase.Download => "загрузка",
            InstallPhase.Verify => "проверка",
            InstallPhase.Unpack => "распаковка",
            _ => "среда выполнения",
        };
        ProgressMessage = notification.Message;
    }

    internal void Complete(HarnessStatus status)
    {
        Apply(status);
        IsInstalling = false;
        ProgressPercent = 100;
        PhaseText = "готово";
        ProgressMessage = null;
    }

    internal void Fail(Exception error)
    {
        Error = ErrorText.Describe(error);
        IsInstalling = false;
        ProgressPercent = null;
        PhaseText = string.Empty;
    }
}
