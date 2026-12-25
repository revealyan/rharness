using System.Collections.ObjectModel;
using System.ComponentModel;
using Rharness.Presentation.Session;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Ряд чипов композера (кадр H): одна строка, только значения, пустые чипы не показываются, видимых — не больше
/// <see cref="MaxVisible"/>, остальные — под «⋯». Приоритет вида: в черновике — проект · харнес · аккаунт · права (модель ещё пуста),
/// после старта — харнес · аккаунт · модель · права (проект уже в шапке чата — под «⋯»). Слушает <see cref="ChipViewModel.ValueText"/>
/// у чипов <see cref="ComposerViewModel"/> и <see cref="SessionViewModel.IsDraft"/>; view отписывает (<see cref="Dispose"/>).
/// </summary>
public sealed class ComposerRow : INotifyPropertyChanged, IDisposable
{
    /// <summary>Сколько чипов спеки видно в ряду (плюс «этот ПК» и «⋯»). Бюджет: колонка чата 796 − поля 64 − отступы карточки 30 =
    /// 702; справа «этот ПК» · контекст-метр · отправка ≈ 184, «+» и «⋯» по 34 → на чипы 450. Реальные значения длинные («Claude Code (OAuth)»
    /// с шевроном ≈ 175 px, «по умолчанию» ≈ 137, «claude-sonnet-4-5» ≈ 139) — четыре уже не влезают, три — с запасом.</summary>
    public const int MaxVisible = 3;

    private readonly ComposerViewModel _composer;
    private readonly SessionViewModel _session;
    private bool _hasOverflow;

    public ComposerRow(SessionViewModel session)
    {
        _session = session;
        _composer = session.Composer;
        foreach (var chip in _composer.Chips)
        {
            chip.PropertyChanged += OnChipChanged;
        }

        _session.PropertyChanged += OnSessionChanged;
        Refresh();
    }

    /// <summary>Композер, над которым построен ряд (view сверяет при смене DataContext).</summary>
    public ComposerViewModel Composer => _composer;

    public ObservableCollection<ChipViewModel> Visible { get; } = [];

    public ObservableCollection<ChipViewModel> Overflow { get; } = [];

    /// <summary>Под «⋯» что-то есть — кнопка «⋯» видна.</summary>
    public bool HasOverflow
    {
        get => _hasOverflow;
        private set
        {
            if (value != _hasOverflow)
            {
                _hasOverflow = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasOverflow)));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChipChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChipViewModel.ValueText))
        {
            Refresh();
        }
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionViewModel.IsDraft))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        string[] priority = _session.IsDraft
            ? ["Проект", "Харнес", "Аккаунт", "Права", "Модель", "Ветка", "Усилие"]
            : ["Харнес", "Аккаунт", "Модель", "Права", "Проект", "Ветка", "Усилие"];
        var filled = priority.Select(label => _composer.Chips.First(chip => chip.Label == label))
            .Where(chip => !string.IsNullOrEmpty(chip.ValueText))
            .ToList();
        // Смена значения (claude → codex) состав ряда не меняет — контейнеры не пересоздаём, чипы обновятся своими биндингами.
        Replace(Visible, filled.Take(MaxVisible).ToList());
        Replace(Overflow, filled.Skip(MaxVisible).ToList());
        HasOverflow = Overflow.Count > 0;
    }

    private static void Replace(ObservableCollection<ChipViewModel> target, IReadOnlyList<ChipViewModel> items)
    {
        if (target.SequenceEqual(items))
        {
            return;
        }

        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    public void Dispose()
    {
        foreach (var chip in _composer.Chips)
        {
            chip.PropertyChanged -= OnChipChanged;
        }

        _session.PropertyChanged -= OnSessionChanged;
    }
}
