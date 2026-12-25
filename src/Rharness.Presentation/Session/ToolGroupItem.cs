using System.Collections.ObjectModel;

namespace Rharness.Presentation.Session;

/// <summary>
/// Группа шагов подряд (между текстом, размышлением, апрувом): «12 шагов · 3 мин · 2 файла +10 −4». Свёрнута по
/// умолчанию, шаги разворачиваются; <see cref="IsOpen"/>, пока инструменты идут подряд — новый <c>toolStart</c>
/// попадает в открытую группу, иначе начинается новая.
/// </summary>
public sealed class ToolGroupItem : TranscriptItem
{
    private bool _isExpanded;
    private bool _isOpen = true;

    public ToolGroupItem(DateTime at) : base(at)
    {
    }

    public ObservableCollection<ToolStepItem> Steps { get; } = [];

    /// <summary>Принимает новые шаги; закрывается любым не-инструментальным элементом.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        internal set => Set(ref _isOpen, value);
    }

    /// <summary>Развёрнута ли человеком; по умолчанию свёрнута.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    /// <summary>Сумма длительностей шагов (закрытых).</summary>
    public int TotalDurationMs => Steps.Where(step => step.DurationMs is { }).Sum(step => step.DurationMs!.Value);

    /// <summary>Сколько разных файлов правилось в группе.</summary>
    public int FileCount => Steps.Where(step => step.FileEdit is not null).Select(step => step.FileEdit!.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count();

    public int AddLines => Steps.Sum(step => step.FileEdit?.AddLines ?? 0);

    public int DelLines => Steps.Sum(step => step.FileEdit?.DelLines ?? 0);

    /// <summary>«2 шага · 400 мс · 1 файл +3 −1» (файлы — если правились).</summary>
    public string Summary
    {
        get
        {
            var text = Formatting.Count(Steps.Count, "шаг", "шага", "шагов") + " · " + Formatting.Duration(TotalDurationMs);
            return FileCount == 0 ? text : text + " · " + Formatting.Count(FileCount, "файл", "файла", "файлов") + $" +{AddLines} −{DelLines}";
        }
    }

    internal void Add(ToolStepItem step)
    {
        Steps.Add(step);
        step.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(ToolStepItem.DurationMs) or nameof(ToolStepItem.FileEdit))
            {
                Refresh();
            }
        };
        Refresh();
    }

    /// <summary>Шаг изменился — пересчитать сводку.</summary>
    internal void Refresh() => RaiseChanged(nameof(Summary), nameof(TotalDurationMs), nameof(FileCount), nameof(AddLines), nameof(DelLines));
}
