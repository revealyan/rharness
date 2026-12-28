using System.Collections.ObjectModel;
using System.Linq;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Фильтр сайдбара по харнесу (R0.11b, features 2.10): сегменты «Все · Claude Code · Codex» над списком — харнесы, которые
/// есть в строках, установлены или в каталоге; пока харнес один — сегментов нет (<see cref="ShowHarnessFilters"/>).
/// Комбинируется с поиском (<see cref="ApplyFilter"/>): строка видна, если подходит и тексту, и харнесу; дерево групп
/// при фильтре по харнесу не распрямляется (распрямляет только поиск).
/// </summary>
public sealed partial class ShellViewModel
{
    public const string AllHarnesses = "Все";

    private string _harnessFilter = AllHarnesses;

    /// <summary>Сегменты: «Все» + харнесы по алфавиту.</summary>
    public ObservableCollection<HarnessFilterOption> HarnessFilters { get; } = [];

    /// <summary>Текущий фильтр: «Все» или имя харнеса (<c>claude</c>, <c>codex</c>).</summary>
    public string HarnessFilter
    {
        get => _harnessFilter;
        set
        {
            if (Set(ref _harnessFilter, value))
            {
                MarkHarnessFilter();
                ApplyFilter();
            }
        }
    }

    public bool ShowHarnessFilters => HarnessFilters.Count > 2;

    /// <summary>Сегмент по клику.</summary>
    public ParameterCommand<HarnessFilterOption> SelectHarnessFilterCommand { get; private set; } = null!;

    private string? HarnessFilterValue => _harnessFilter == AllHarnesses ? null : _harnessFilter;

    /// <summary>Пересобирает сегменты по строкам и контексту запуска; харнеса, которым фильтровали, больше нет — «Все».</summary>
    private void RebuildHarnessFilters()
    {
        var names = _items.Values.Select(item => item.Harness)
            .Concat(_installedHarnesses)
            .Concat(_catalog.Select(entry => entry.Name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(name => new HarnessFilterOption(name));
        var next = new[] { new HarnessFilterOption(null) }.Concat(names).ToArray();
        if (!HarnessFilters.Select(option => option.Harness).SequenceEqual(next.Select(option => option.Harness)))
        {
            HarnessFilters.Clear();
            foreach (var option in next)
            {
                HarnessFilters.Add(option);
            }

            OnPropertyChanged(nameof(ShowHarnessFilters));
        }

        if (HarnessFilters.All(option => option.Harness != HarnessFilterValue))
        {
            _harnessFilter = AllHarnesses;
            OnPropertyChanged(nameof(HarnessFilter));
        }

        MarkHarnessFilter();
    }

    private void MarkHarnessFilter()
    {
        foreach (var option in HarnessFilters)
        {
            option.IsSelected = option.Harness == HarnessFilterValue;
        }
    }
}
