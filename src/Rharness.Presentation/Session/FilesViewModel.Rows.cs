using System.Collections.ObjectModel;

namespace Rharness.Presentation.Session;

/// <summary>Видимые строки дерева панели «Файлы» — плоский список для ItemsControl (отступ — по глубине узла).</summary>
public sealed partial class FilesViewModel
{
    /// <summary>Видимые строки (свернутое — без детей): корень и дети раскрытых каталогов, в порядке обхода.</summary>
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
}
