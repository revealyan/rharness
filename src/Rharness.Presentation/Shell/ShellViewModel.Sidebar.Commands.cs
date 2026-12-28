using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Команды сайдбара (R0.3): свёртка, поиск, архив; действия строки — продолжить, переименовать, архивировать /
/// восстановить, закрыть, свернуть дочек; действия группы — новая сессия здесь, переименовать / убрать проект,
/// сделать проектом. Действия строки открывают её сессию (<see cref="Open"/>) и работают через команды <see cref="SessionViewModel"/>.
/// </summary>
public sealed partial class ShellViewModel
{
    public RharnessCommand ToggleSidebarCommand { get; private set; } = null!;

    public RharnessCommand ToggleArchiveCommand { get; private set; } = null!;

    /// <summary>Ctrl+F / Ctrl+K: развернуть сайдбар и сфокусировать поле поиска.</summary>
    public RharnessCommand OpenSearchCommand { get; private set; } = null!;

    /// <summary>Архивировать закрытую строку (features 2.12, 4.40).</summary>
    public ParameterCommand<SessionListItemViewModel> ArchiveCommand { get; private set; } = null!;

    public ParameterCommand<SessionListItemViewModel> UnarchiveCommand { get; private set; } = null!;

    /// <summary>Продолжить закрытую/умершую сессию (features 2.12): открывает её и вводит режим возобновления.</summary>
    public ParameterCommand<SessionListItemViewModel> ResumeSessionCommand { get; private set; } = null!;

    /// <summary>Переименовать (features 2.7): открывает сессию и правку имени в шапке чата.</summary>
    public ParameterCommand<SessionListItemViewModel> RenameSessionCommand { get; private set; } = null!;

    public ParameterCommand<SessionListItemViewModel> CloseSessionCommand { get; private set; } = null!;

    /// <summary>Шеврон у родителя: свернуть/развернуть дочерние строки.</summary>
    public ParameterCommand<SessionListItemViewModel> ToggleChildrenCommand { get; private set; } = null!;

    public ParameterCommand<ProjectGroupViewModel> NewSessionInGroupCommand { get; private set; } = null!;

    public ParameterCommand<ProjectGroupViewModel> RenameProjectCommand { get; private set; } = null!;

    public ParameterCommand<ProjectGroupViewModel> CommitProjectRenameCommand { get; private set; } = null!;

    public ParameterCommand<ProjectGroupViewModel> CancelProjectRenameCommand { get; private set; } = null!;

    public ParameterCommand<ProjectGroupViewModel> RemoveProjectCommand { get; private set; } = null!;

    /// <summary>«прочая папка» → проект с именем папки.</summary>
    public ParameterCommand<ProjectGroupViewModel> MakeProjectCommand { get; private set; } = null!;

    /// <summary>«+ Проект» — диалог выбора папки.</summary>
    public RharnessCommand AddProjectCommand { get; private set; } = null!;

    private void InitSidebarCommands()
    {
        SelectHarnessFilterCommand = new ParameterCommand<HarnessFilterOption>(option => HarnessFilter = option.Harness ?? AllHarnesses);
        ToggleSidebarCommand = new RharnessCommand(() =>
        {
            Layout.IsSidebarCollapsed = !Layout.IsSidebarCollapsed;
            return Task.CompletedTask;
        }, dispatcher: _dispatcher);
        ToggleArchiveCommand = new RharnessCommand(() =>
        {
            IsArchiveVisible = !IsArchiveVisible;
            return Task.CompletedTask;
        }, dispatcher: _dispatcher);
        OpenSearchCommand = new RharnessCommand(() =>
        {
            Layout.IsSidebarCollapsed = false;
            IsSearchOpen = true;
            return Task.CompletedTask;
        }, dispatcher: _dispatcher);
        ClearSearchCommand = new RharnessCommand(() =>
        {
            ClearSearch();
            return Task.CompletedTask;
        }, dispatcher: _dispatcher);
        ArchiveCommand = new ParameterCommand<SessionListItemViewModel>(item => _ = ArchiveAsync(item), item => item.CanArchive);
        UnarchiveCommand = new ParameterCommand<SessionListItemViewModel>(item => _ = UnarchiveAsync(item), item => item.IsArchived);
        ResumeSessionCommand = new ParameterCommand<SessionListItemViewModel>(item => _ = Open(item).ResumeCommand.ExecuteAsync(), item => !item.IsLive);
        RenameSessionCommand = new ParameterCommand<SessionListItemViewModel>(item => _ = Open(item).BeginRenameCommand.ExecuteAsync());
        CloseSessionCommand = new ParameterCommand<SessionListItemViewModel>(item => _ = CloseAsync(item), item => item.IsLive);
        ToggleChildrenCommand = new ParameterCommand<SessionListItemViewModel>(item =>
        {
            item.IsExpanded = !item.IsExpanded;
            GroupOf(item)?.Rebuild();
        }, item => item.HasChildren);
        NewSessionInGroupCommand = new ParameterCommand<ProjectGroupViewModel>(group =>
        {
            var draft = NewSession();
            draft.Composer.Project.Value = group.ProjectPath;
        });
        RenameProjectCommand = new ParameterCommand<ProjectGroupViewModel>(group =>
        {
            group.RenameText = group.Name;
            group.IsRenaming = true;
        }, group => group.IsProject && !group.IsRenaming);
        CommitProjectRenameCommand = new ParameterCommand<ProjectGroupViewModel>(group => _ = RenameProjectAsync(group), group => group.CanCommitRename);
        CancelProjectRenameCommand = new ParameterCommand<ProjectGroupViewModel>(group => group.IsRenaming = false, group => group.IsRenaming);
        RemoveProjectCommand = new ParameterCommand<ProjectGroupViewModel>(group => _ = RemoveProjectAsync(group), group => group.IsProject);
        MakeProjectCommand = new ParameterCommand<ProjectGroupViewModel>(group => _ = MakeProjectAsync(group), group => !group.IsProject);
        AddProjectCommand = new RharnessCommand(AddProjectAsync, dispatcher: _dispatcher);
    }

    private void RaiseSidebarCounters() => RaiseChanged(nameof(ArchivedCount), nameof(ArchiveText), nameof(LiveSessions), nameof(HasNoResults));
}
