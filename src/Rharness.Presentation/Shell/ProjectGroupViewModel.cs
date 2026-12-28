using System.Collections.ObjectModel;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Группа сайдбара (features 2.2–2.4, 2.6): проект — папка, добавленная в список вручную (<see cref="ProjectId"/>, имя
/// <see cref="Name"/> — ручное или имя папки), — или «прочая папка» для сессий вне проектов (ключ — путь без учёта
/// регистра). Внутри — дерево: строки с <c>parentId</c> под своим родителем (отступ 16), последние сверху; родитель
/// сворачивается по шеврону. Список <see cref="Sessions"/> плоский, но упорядочен как дерево (родитель → его дочерние);
/// раскладку каждой строки (depth, видимость) ставит <see cref="Rebuild"/>. Поиск (<see cref="Filter"/>) оставляет
/// подходящие строки (дерево на время поиска распрямляется), не подходящие — прячет.
/// </summary>
/// <param name="projectPath">Папка проекта (ключ «прочей папки»).</param>
/// <param name="projectId">Id проекта из <c>project/list</c>; null — «прочая папка».</param>
public sealed class ProjectGroupViewModel(string projectPath, string? projectId = null) : ViewModelBase
{
    private string? _name;
    private bool _isExpanded = true;
    private bool _isRenaming;
    private string _renameText = string.Empty;
    private string _query = string.Empty;
    private string? _harness;

    public string ProjectPath { get; internal set; } = projectPath;

    public string? ProjectId { get; } = projectId;

    /// <summary>Главная, которой принадлежит группа: команды меню «⋯» биндятся из попапа — ссылки на предков основного дерева там нет.</summary>
    public ShellViewModel? Shell { get; internal set; }

    /// <summary>Проект из списка (создан вручную); иначе — «прочая папка», которую сессии образовали сами.</summary>
    public bool IsProject => ProjectId is not null;

    /// <summary>Ключ в <c>Shell._groups</c>: проект — по id, прочая папка — по пути.</summary>
    public static string Key(string? projectId, string projectPath) =>
        projectId is { } id ? "p:" + id : "path:" + projectPath.TrimEnd('\\', '/').ToUpperInvariant();

    /// <summary>Ручное имя проекта (из <c>project/list</c> или <c>project/rename</c>); null — имя папки.</summary>
    public string? CustomName
    {
        get => _name;
        internal set
        {
            if (Set(ref _name, value))
            {
                OnPropertyChanged(nameof(Name));
            }
        }
    }

    /// <summary>Заголовок группы: имя проекта или последняя папка пути; пусто — «без проекта».</summary>
    public string Name => _name ?? FolderName(ProjectPath);

    /// <summary>Имя папки: последняя часть пути; корень диска — весь путь.</summary>
    public static string FolderName(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        if (trimmed.Length == 0)
        {
            return "(без проекта)";
        }

        var index = trimmed.LastIndexOfAny(['\\', '/']);
        return index < 0 ? trimmed : trimmed[(index + 1)..];
    }

    public ObservableCollection<SessionListItemViewModel> Sessions { get; } = [];

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    /// <summary>Правка имени проекта открыта: view показывает поле вместо заголовка.</summary>
    public bool IsRenaming
    {
        get => _isRenaming;
        internal set
        {
            if (Set(ref _isRenaming, value))
            {
                OnPropertyChanged(nameof(CanCommitRename));
            }
        }
    }

    public string RenameText
    {
        get => _renameText;
        set
        {
            if (Set(ref _renameText, value))
            {
                OnPropertyChanged(nameof(CanCommitRename));
            }
        }
    }

    public bool CanCommitRename => IsRenaming && !string.IsNullOrWhiteSpace(RenameText);

    /// <summary>Есть хоть одна видимая строка (поиск не спрятал все) — группа показана. Пустой проект (сессий ещё нет)
    /// показан всегда — по имени/пути он тоже участвует в поиске; «прочая папка» пустой не бывает (уходит с последней строкой).</summary>
    public bool IsVisible { get; private set; } = true;

    /// <summary>Идёт поиск — дерево распрямлено, показаны только подходящие строки.</summary>
    public bool IsSearching => _query.Length > 0;

    public int VisibleCount => Sessions.Count(session => !session.IsHidden);

    public DateTime? LastEventAt => Sessions.Count == 0 ? null : Sessions.Max(session => session.LastEventAt ?? session.CreatedAt);

    public bool NeedsAttention => Sessions.Any(session => session.NeedsAttention);

    public int WaitingCount => Sessions.Count(session => session.NeedsAttention);

    /// <summary>Добавляет строку (или обновляет, если она уже в группе) и пересобирает дерево: последние сверху.</summary>
    internal void Add(SessionListItemViewModel item)
    {
        if (!Sessions.Contains(item))
        {
            Sessions.Add(item);
        }

        Rebuild();
    }

    /// <summary>Убирает строку (дочки убранного родителя становятся своими строками); false — её не было.</summary>
    internal bool Remove(string sessionId)
    {
        var item = Sessions.FirstOrDefault(session => session.SessionId == sessionId);
        if (item is null || !Sessions.Remove(item))
        {
            return false;
        }

        Rebuild();
        return true;
    }

    /// <summary>Фильтр поиска (подстрока без учёта регистра; пусто — всё) и по харнесу (null — любой, R0.11b).</summary>
    internal void Filter(string query, string? harness = null)
    {
        _query = query.Trim();
        _harness = harness;
        Rebuild();
    }

    /// <summary>Упорядочивает список как дерево и ставит каждой строке depth/видимость; счётчики группы.</summary>
    internal void Rebuild()
    {
        var inGroup = Sessions.ToDictionary(session => session.SessionId, StringComparer.Ordinal);
        var roots = Sessions.Where(session => session.ParentId is not { } parent || !inGroup.ContainsKey(parent))
            .OrderByDescending(Time).ToList();
        List<SessionListItemViewModel> ordered = [];
        foreach (var root in roots)
        {
            Append(root, 0, true, ordered);
        }

        for (var index = 0; index < ordered.Count; index++)
        {
            var current = Sessions.IndexOf(ordered[index]);
            if (current != index)
            {
                Sessions.Move(current, index);
            }
        }

        IsVisible = Sessions.Count == 0 ? GroupMatches(_query) : Sessions.Any(session => !session.IsHidden);
        RaiseChanged(nameof(IsVisible), nameof(IsSearching), nameof(LastEventAt), nameof(NeedsAttention), nameof(WaitingCount), nameof(VisibleCount));
    }

    /// <summary>Имя или путь проекта содержит подстроку (без регистра); пустая строка — подходит всё.</summary>
    private bool GroupMatches(string query) => query.Length == 0
        || Name.Contains(query, StringComparison.OrdinalIgnoreCase)
        || ProjectPath.Contains(query, StringComparison.OrdinalIgnoreCase);

    /// <summary>Строка и все её потомки: в обычном режиме — под родителем (depth 1), свёрнутый родитель прячет дочерние,
    /// фильтр по харнесу прячет чужие (дерево остаётся); в поиске — только подходящие, распрямлены (depth 0).</summary>
    private void Append(SessionListItemViewModel item, int depth, bool parentExpanded, List<SessionListItemViewModel> ordered)
    {
        var children = Sessions.Where(session => string.Equals(session.ParentId, item.SessionId, StringComparison.Ordinal))
            .OrderByDescending(Time).ToList();
        if (_query.Length > 0)
        {
            item.Depth = 0;
            item.HasChildren = false;
            item.IsHidden = !item.Matches(_query, _harness);
            ordered.Add(item);
            foreach (var child in children)
            {
                Append(child, 0, true, ordered);
            }

            return;
        }

        item.Depth = depth;
        item.HasChildren = children.Any(child => child.Matches(string.Empty, _harness)); // шеврон — только если дочерние видны
        item.IsHidden = (depth > 0 && !parentExpanded) || !item.Matches(string.Empty, _harness);
        ordered.Add(item);
        foreach (var child in children)
        {
            Append(child, Math.Min(depth + 1, 1), item.IsExpanded, ordered);
        }
    }

    private static DateTime Time(SessionListItemViewModel session) => session.LastEventAt ?? session.CreatedAt;
}
