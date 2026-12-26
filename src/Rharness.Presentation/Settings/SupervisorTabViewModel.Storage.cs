using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Блок «Архив и хранение» (features 4.39, кадр v2 «14 — Архив и хранение»): статистика базы (<c>storage/stats</c>), чистка
/// закрытых старше N дней — dry run → текст «будет удалено» → подтверждение → <c>storage/prune</c>; экспорт закрытой сессии
/// в JSONL (<c>session/list includeArchived</c> → <c>storage/export</c>); сжать базу (<c>storage/vacuum</c>); удалить всё,
/// кроме живых, — с подтверждением (<c>storage/clear confirm</c>). Живые сессии не трогает ни один метод.
/// </summary>
public sealed partial class SupervisorTabViewModel
{
    private const int PruneMinDays = 1;
    private const int PruneMaxDays = 3650;

    private StorageStatsResult? _stats;
    private int _pruneDays = 30;
    private string? _prunePreviewText;
    private string? _storageText;
    private bool _isClearConfirming;
    private IReadOnlyList<ChipOption<string>> _closedSessions = [];
    private ChipOption<string>? _selectedExportSession;
    private string? _exportPathText;

    private void CreateStorageCommands(IUiDispatcher dispatcher)
    {
        PruneDryRunCommand = new RharnessCommand(() => PruneAsync(dryRun: true), () => PruneDays is >= PruneMinDays and <= PruneMaxDays, dispatcher);
        PruneConfirmCommand = new RharnessCommand(() => PruneAsync(dryRun: false), () => HasPrunePreview, dispatcher);
        PruneCancelCommand = new RharnessCommand(() =>
        {
            PrunePreviewText = null;
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        ExportCommand = new RharnessCommand(ExportAsync, () => SelectedExportSession is not null, dispatcher);
        VacuumCommand = new RharnessCommand(VacuumAsync, () => Stats is not null, dispatcher);
        BeginClearCommand = new RharnessCommand(() =>
        {
            IsClearConfirming = true;
            return Task.CompletedTask;
        }, () => Stats is { Sessions.Closed: > 0 } or { Sessions.Exited: > 0 }, dispatcher);
        ConfirmClearCommand = new RharnessCommand(ClearAsync, () => IsClearConfirming, dispatcher);
        CancelClearCommand = new RharnessCommand(() =>
        {
            IsClearConfirming = false;
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
    }

    public StorageStatsResult? Stats
    {
        get => _stats;
        private set
        {
            if (Set(ref _stats, value))
            {
                RaiseChanged(nameof(DbSizeText), nameof(SessionsText), nameof(EventsText), nameof(OldestText), nameof(DbPathText));
                VacuumCommand.RaiseCanExecuteChanged();
                BeginClearCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string DbSizeText => Formatting.Bytes(Stats?.DbSizeBytes);

    public string SessionsText => Stats is { } stats
        ? $"живых {stats.Sessions.Live} · закрытых {stats.Sessions.Closed} · умерших {stats.Sessions.Exited}"
        : string.Empty;

    public string EventsText => Stats is { } stats ? Formatting.Count((int)Math.Min(stats.Events, int.MaxValue), "событие", "события", "событий") : string.Empty;

    public string OldestText => Stats?.OldestEventAt is { } at ? "старейшее " + at.ToLocalTime().ToString("dd.MM.yyyy HH:mm") : "база пуста";

    public string DbPathText => Stats?.DbPath ?? string.Empty;

    /// <summary>«Старше N дней» для чистки: 1–3650.</summary>
    public int PruneDays
    {
        get => _pruneDays;
        set
        {
            if (Set(ref _pruneDays, value))
            {
                PruneDryRunCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Dry run посчитал — показываем текст и «Удалить» / «Отмена».</summary>
    public string? PrunePreviewText
    {
        get => _prunePreviewText;
        private set
        {
            if (Set(ref _prunePreviewText, value))
            {
                OnPropertyChanged(nameof(HasPrunePreview));
                PruneConfirmCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasPrunePreview => PrunePreviewText is not null;

    /// <summary>Итог последнего действия: «Удалено: 3 сессии, 412 событий» · «База перестроена: 512 КБ» · ошибка текстом.</summary>
    public string? StorageText
    {
        get => _storageText;
        private set => Set(ref _storageText, value);
    }

    public bool IsClearConfirming
    {
        get => _isClearConfirming;
        private set
        {
            if (Set(ref _isClearConfirming, value))
            {
                ConfirmClearCommand.RaiseCanExecuteChanged(); // кнопка «Удалить всё» оживает вместе с подтверждением
            }
        }
    }

    public string ClearPrompt => "Удалить всё, кроме живых сессий, вместе с историей? Экспортируйте нужное заранее — отменить будет нельзя.";

    /// <summary>Закрытые и умершие сессии (включая архив) — что можно экспортировать.</summary>
    public IReadOnlyList<ChipOption<string>> ClosedSessions
    {
        get => _closedSessions;
        private set => Set(ref _closedSessions, value);
    }

    public ChipOption<string>? SelectedExportSession
    {
        get => _selectedExportSession;
        set
        {
            if (Set(ref _selectedExportSession, value))
            {
                ExportCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string? ExportPathText
    {
        get => _exportPathText;
        private set => Set(ref _exportPathText, value);
    }

    public RharnessCommand PruneDryRunCommand { get; private set; } = null!;

    public RharnessCommand PruneConfirmCommand { get; private set; } = null!;

    public RharnessCommand PruneCancelCommand { get; private set; } = null!;

    public RharnessCommand ExportCommand { get; private set; } = null!;

    public RharnessCommand VacuumCommand { get; private set; } = null!;

    public RharnessCommand BeginClearCommand { get; private set; } = null!;

    public RharnessCommand ConfirmClearCommand { get; private set; } = null!;

    public RharnessCommand CancelClearCommand { get; private set; } = null!;
}
