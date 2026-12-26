using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Проекты сайдбара (features 2.2, 2.4): <c>project/list</c> даёт группы с именами (созданные вручную папки), сессии
/// привязываются к ним супервизором по пути (<c>projectId</c>); сессии вне проектов группируются по папке, как раньше.
/// «+ Проект» — выбор папки диалогом Desktop (<see cref="IFolderPicker"/>) → <c>project/create</c>; «Переименовать» →
/// <c>project/rename</c>; «Убрать из списка» → <c>project/remove</c> (сессии остаются «прочей папкой»).
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>Ответ <c>project/list</c>: группы проектов по именам; проект без сессий тоже показывается (пустая группа).</summary>
    private void ApplyProjects(ProjectListResult result)
    {
        var ids = new HashSet<string>(result.Projects.Select(project => project.Id), StringComparer.Ordinal);
        foreach (var project in result.Projects)
        {
            var key = ProjectGroupViewModel.Key(project.Id, project.Path);
            if (!_groups.TryGetValue(key, out var group))
            {
                group = new ProjectGroupViewModel(project.Path, project.Id) { CustomName = project.Name, Shell = this };
                _groups[key] = group;
                Projects.Add(group);
            }
            else
            {
                group.CustomName = project.Name;
                group.ProjectPath = project.Path;
            }
        }

        // проекта в списке больше нет (убрали с другой машины) — его строки станут «прочей папкой» после session/list
        foreach (var stale in Projects.Where(group => group.IsProject && !ids.Contains(group.ProjectId!)).ToList())
        {
            var rows = stale.Sessions.ToList();
            RemoveGroup(stale);
            foreach (var row in rows)
            {
                row.ProjectId = null;
                AddItem(row);
            }
        }

        Touch();
    }

    /// <summary>Новая группа для строки: проект по id (или по пути — пока супервизор не прислал <c>projectId</c>), иначе «прочая папка».</summary>
    private ProjectGroupViewModel GroupFor(SessionListItemViewModel item)
    {
        if (item.ProjectId is null)
        {
            var byPath = Projects.FirstOrDefault(group => group.IsProject && SamePath(group.ProjectPath, item.ProjectPath));
            if (byPath is not null)
            {
                item.ProjectId = byPath.ProjectId;
            }
        }

        var key = ProjectGroupViewModel.Key(item.ProjectId, item.ProjectPath);
        if (_groups.TryGetValue(key, out var existing))
        {
            return existing;
        }

        var group = new ProjectGroupViewModel(item.ProjectPath, item.ProjectId) { Shell = this };
        _groups[key] = group;
        Projects.Add(group);
        return group;
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(left.TrimEnd('\\', '/'), right.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>«+ Проект»: диалог выбора папки → <c>project/create</c>; имя по умолчанию — имя папки. Отмена диалога — ничего.</summary>
    public async Task AddProjectAsync()
    {
        string? path;
        try
        {
            path = await _folderPicker.PickFolderAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
            return;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var project = await _client.Projects.CreateAsync(path).ConfigureAwait(false);
            _dispatcher.Post(() => ApplyProjects(new ProjectListResult(ExistingProjects().Append(project).ToArray())));
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
        }
    }

    public async Task RenameProjectAsync(ProjectGroupViewModel group)
    {
        var name = group.RenameText.Trim();
        if (group.ProjectId is not { } id || name.Length == 0)
        {
            return;
        }

        try
        {
            await _client.Projects.RenameAsync(id, name).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                group.CustomName = name;
                group.IsRenaming = false;
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
        }
    }

    /// <summary>«Убрать из списка»: проект отвязывается, его сессии остаются как «прочая папка» (их принесёт session/list).</summary>
    public async Task RemoveProjectAsync(ProjectGroupViewModel group)
    {
        if (group.ProjectId is not { } id)
        {
            return;
        }

        try
        {
            await _client.Projects.RemoveAsync(id).ConfigureAwait(false);
            await RefreshAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
        }
    }

    /// <summary>«прочая папка» → проект с именем папки (то же <c>project/create</c>, путь уже известен).</summary>
    public async Task MakeProjectAsync(ProjectGroupViewModel group)
    {
        if (group.IsProject)
        {
            return;
        }

        try
        {
            var project = await _client.Projects.CreateAsync(group.ProjectPath).ConfigureAwait(false);
            _dispatcher.Post(() => ApplyProjects(new ProjectListResult(ExistingProjects().Append(project).ToArray())));
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
        }
    }

    private ProjectInfo[] ExistingProjects() =>
        [.. Projects.Where(group => group.IsProject).Select(group => new ProjectInfo(group.ProjectId!, group.Name, group.ProjectPath, DateTime.UtcNow))];
}
