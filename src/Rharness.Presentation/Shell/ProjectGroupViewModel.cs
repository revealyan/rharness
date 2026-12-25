using System.Collections.ObjectModel;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Группа сайдбара — проект (папка) и его сессии (features 4.1): последние сверху, сворачивается.
/// Ключ группы — путь без учёта регистра (Windows); имя — последняя папка пути.
/// </summary>
public sealed class ProjectGroupViewModel(string projectPath) : ViewModelBase
{
    private bool _isExpanded = true;

    public string ProjectPath { get; } = projectPath;

    public ObservableCollection<SessionListItemViewModel> Sessions { get; } = [];

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    /// <summary>Имя проекта: последняя папка пути; корень диска — весь путь; пусто (сессия вне оболочки, путь неизвестен) — «без проекта».</summary>
    public string Name
    {
        get
        {
            var trimmed = ProjectPath.TrimEnd('\\', '/');
            if (trimmed.Length == 0)
            {
                return "(без проекта)";
            }

            var index = trimmed.LastIndexOfAny(['\\', '/']);
            return index < 0 ? trimmed : trimmed[(index + 1)..];
        }
    }

    public DateTime? LastEventAt => Sessions.Count == 0 ? null : Sessions.Max(session => session.LastEventAt ?? session.CreatedAt);

    public bool NeedsAttention => Sessions.Any(session => session.NeedsAttention);

    public int WaitingCount => Sessions.Count(session => session.NeedsAttention);

    /// <summary>Добавляет строку (или обновляет, если она уже в группе) и пересортировывает: последние сверху.</summary>
    internal void Add(SessionListItemViewModel item)
    {
        if (!Sessions.Contains(item))
        {
            Sessions.Add(item);
        }

        Sort();
    }

    internal bool Remove(string sessionId)
    {
        var item = Sessions.FirstOrDefault(session => session.SessionId == sessionId);
        return item is not null && Sessions.Remove(item);
    }

    /// <summary>Последние сверху (по последнему событию или времени создания).</summary>
    internal void Sort()
    {
        var ordered = Sessions.OrderByDescending(session => session.LastEventAt ?? session.CreatedAt).ToList();
        for (var index = 0; index < ordered.Count; index++)
        {
            var current = Sessions.IndexOf(ordered[index]);
            if (current != index)
            {
                Sessions.Move(current, index);
            }
        }

        RaiseChanged(nameof(LastEventAt), nameof(NeedsAttention), nameof(WaitingCount));
    }
}
