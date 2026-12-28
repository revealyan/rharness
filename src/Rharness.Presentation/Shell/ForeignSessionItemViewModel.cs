using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Строка диалога «Импорт» (features 2.5, R0.4): чужая сессия харнеса из <c>foreign/list</c> — имя (или «Без имени»),
/// папка проекта, когда была, сколько реплик, размер; <see cref="Imported"/> — уже в нашей базе (серым, с галочкой).
/// </summary>
public sealed class ForeignSessionItemViewModel : ViewModelBase
{
    public ForeignSessionItemViewModel(ForeignSessionInfo info)
    {
        NativeId = info.NativeId;
        ProjectPath = info.ProjectPath;
        Title = string.IsNullOrWhiteSpace(info.Title) ? "Без имени" : info.Title!;
        LastAt = info.LastAt;
        MessageCount = info.MessageCount;
        SizeBytes = info.SizeBytes;
        Sampled = info.Sampled;
        Imported = info.Imported;
        Model = info.Model;
    }

    public string NativeId { get; }

    public string Title { get; }

    /// <summary>Папка проекта целиком; имя папки — <see cref="ProjectName"/>.</summary>
    public string ProjectPath { get; }

    public string ProjectName => Path.TrimEndingDirectorySeparator(ProjectPath).Split(['\\', '/']).LastOrDefault() ?? ProjectPath;

    public DateTime LastAt { get; }

    public int MessageCount { get; }

    public long SizeBytes { get; }

    /// <summary>Файл читан частично — <see cref="MessageCount"/> нижняя граница («≥»).</summary>
    public bool Sampled { get; }

    public bool Imported { get; }

    public string? Model { get; }

    /// <summary>«28 дек, 14:05» — локальное время последней записи.</summary>
    public string LastAtText => LastAt.ToLocalTime().ToString("d MMM, HH:mm", Formatting.Culture) ?? string.Empty;

    /// <summary>«≥ 120 реплик · 2,3 МБ» — вторая строка.</summary>
    public string SummaryText =>
        (Sampled ? "≥ " : string.Empty) + Formatting.Count(MessageCount, "реплика", "реплики", "реплик")
        + (SizeBytes > 0 ? " · " + Formatting.Bytes(SizeBytes) : string.Empty);

    /// <summary>Имя или папка содержит строку (без учёта регистра).</summary>
    public bool Matches(string query) => query.Length == 0
        || Title.Contains(query, StringComparison.OrdinalIgnoreCase)
        || ProjectPath.Contains(query, StringComparison.OrdinalIgnoreCase);
}
