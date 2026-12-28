using System.Collections.ObjectModel;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>Дерево панели «Файлы»: плоский <c>files/tree</c> → записи по родителю, дети каталога — при первом раскрытии.</summary>
public sealed partial class FilesViewModel
{
    /// <summary>Записи плоского списка по родительскому каталогу (путь с <c>/</c>; корень — пустая строка); null — дерево не читали.</summary>
    private Dictionary<string, List<FileEntry>>? ByParent;

    /// <summary>
    /// Прочитать дерево и применить: раскрытые каталоги остаются раскрытыми (дети пересобираются), выбранная строка —
    /// по пути. Корень один — папка проекта; остальные записи — по родителю.
    /// </summary>
    public async Task LoadTreeAsync(string projectPath, int generation)
    {
        var tree = await _client!.Files.TreeAsync(projectPath).ConfigureAwait(false);
        _dispatcher.Post(() =>
        {
            if (generation == _generation)
            {
                ApplyTree(tree);
            }
        });
    }

    public void ApplyTree(FilesTreeResult tree)
    {
        var expanded = new HashSet<string>(Roots.SelectMany(Descendants).Where(node => node.IsExpanded && node.IsDirectory).Select(node => node.Path), StringComparer.Ordinal);
        var selectedPath = Selected?.Path;
        Roots.Clear();
        ByParent = tree.Entries.GroupBy(entry => ParentOf(entry.Path)).ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        _truncated = tree.Truncated;
        var root = new FileNodeViewModel(string.Empty, FileEntryKind.Directory, null) { DisplayName = RootName(tree.Root) };
        Roots.Add(root);
        BuildChildren(root, expanded);
        root.IsExpanded = true;
        Selected = selectedPath is { } path ? Descendants(root).FirstOrDefault(node => node.Path == path) : null;
        RebuildRows();
        IsLoaded = true;
        SetStatus(DescribeTree(tree.Entries.Length), false);
    }

    /// <summary>Дети каталога из плоского списка; раскрытые — рекурсивно (не глубже 64 уровней).</summary>
    private void BuildChildren(FileNodeViewModel node, HashSet<string> expanded, int depth = 0)
    {
        node.Children.Clear();
        node.ChildrenBuilt = true;
        if (ByParent is not { } byParent)
        {
            return;
        }

        foreach (var entry in byParent.GetValueOrDefault(node.Path) ?? [])
        {
            var child = new FileNodeViewModel(entry.Path, entry.Kind == FileKind.Dir ? FileEntryKind.Directory : FileEntryKind.File, entry.Size, entry.Ignored);
            node.Children.Add(child);
            if (child.IsDirectory && depth < 64 && expanded.Contains(child.Path))
            {
                BuildChildren(child, expanded, depth + 1);
                child.IsExpanded = true;
            }
        }
    }

    /// <summary>Шеврон: свернуть, развернуть или (первый раз) построить детей и развернуть.</summary>
    public void Toggle(FileNodeViewModel node)
    {
        if (!node.IsDirectory)
        {
            return;
        }

        if (!node.ChildrenBuilt)
        {
            BuildChildren(node, []);
            node.IsExpanded = true;
        }
        else
        {
            node.IsExpanded = !node.IsExpanded;
        }

        RebuildRows();
    }

    /// <summary>Видимые строки дерева (свернутое — без детей): корень и дети раскрытых каталогов, в порядке обхода — для ItemsControl.</summary>
    public ObservableCollection<FileNodeViewModel> Rows { get; } = [];

    public void RebuildRows()
    {
        Rows.Clear();
        if (Roots.Count > 0)
        {
            Walk(Roots[0]);
        }

        return;

        void Walk(FileNodeViewModel node)
        {
            Rows.Add(node);
            if (node.IsDirectory && node.IsExpanded)
            {
                foreach (var child in node.Children)
                {
                    Walk(child);
                }
            }
        }
    }

    /// <summary>Имя корня — последняя папка канонического пути («C:/work/app» → «app»); пусто — «Проект».</summary>
    private static string? RootName(string? root)
    {
        if (string.IsNullOrEmpty(root))
        {
            return null;
        }

        var trimmed = root.TrimEnd('\\', '/');
        var index = trimmed.LastIndexOfAny(['\\', '/']);
        return index < 0 || index == trimmed.Length - 1 ? null : trimmed[(index + 1)..];
    }

    /// <summary>Клик по строке: каталог — раскрыть/свернуть, файл — показать в области просмотра.</summary>
    public void Open(FileNodeViewModel node)
    {
        if (node.IsDirectory)
        {
            Toggle(node);
            return;
        }

        Selected = node;
        _ = ShowPreviewAsync(node);
    }

    private static IEnumerable<FileNodeViewModel> Descendants(FileNodeViewModel node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var grand in Descendants(child))
            {
                yield return grand;
            }
        }
    }

    private static string ParentOf(string path)
    {
        var index = path.LastIndexOf('/');
        return index < 0 ? string.Empty : path[..index];
    }

    private string DescribeTree(int count) =>
        Formatting.Count(count, "запись", "записи", "записей") + (_truncated ? " · обрезано по лимиту" : string.Empty);
}
