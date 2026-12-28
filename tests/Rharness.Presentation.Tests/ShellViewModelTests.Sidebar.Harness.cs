using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Tests;

/// <summary>
/// R0.11b — фильтр сайдбара по харнесу: сегменты «Все · Claude Code · Codex» (харнесы строк и контекста запуска; один харнес —
/// сегментов нет), фильтр прячет чужие строки и группы, дерево не распрямляется, с поиском комбинируется «И»; харнес исчез
/// из списка и контекста — фильтр «Все».
/// </summary>
public partial class ShellViewModelTests
{
    /// <summary>Список сайдбара, где «карточки приложения» (s_site) — сессия Codex.</summary>
    private const string MixedList =
        """{"sessions":[{"sessionId":"s_parent","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"idle","waitingForApproval":false,"createdAt":"2026-12-26T09:00:00.000Z","lastEventAt":"2026-12-26T10:00:00.000Z","title":"План фриланса","projectId":"p_1"},{"sessionId":"s_child","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","model":"sonnet","state":"exited","waitingForApproval":false,"createdAt":"2026-12-26T10:30:00.000Z","lastEventAt":"2026-12-26T10:40:00.000Z","title":"План фриланса","parentId":"s_parent","endReason":"closed","projectId":"p_1"},{"sessionId":"s_orphan","harness":"claude","accountId":"claude:oauth","projectPath":"C:\\work\\app","state":"idle","waitingForApproval":false,"createdAt":"2026-12-26T08:00:00.000Z","lastEventAt":"2026-12-26T08:10:00.000Z","parentId":"s_gone"},{"sessionId":"s_site","harness":"codex","accountId":"zai-codex","projectPath":"C:\\work\\site","model":"gpt-5-codex","state":"running","waitingForApproval":false,"createdAt":"2026-12-26T07:00:00.000Z","lastEventAt":"2026-12-26T09:30:00.000Z","title":"карточки приложения"}]}""";

    [Fact]
    public async Task ФильтрХарнеса_Сегменты_ПрячетЧужие_ДеревоНеРаспрямляется_СПоиском_И()
    {
        await using var supervisor = SidebarSupervisor(s => s.On(Methods.SessionList, MixedList));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        var groups = shell.Projects.ToDictionary(group => group.ProjectId ?? group.ProjectPath);
        Assert.Equal(["Все", "Claude Code", "Codex"], shell.HarnessFilters.Select(option => option.Title).ToArray());
        Assert.Equal([null, "claude", "codex"], shell.HarnessFilters.Select(option => option.Harness).ToArray());
        Assert.True(shell.ShowHarnessFilters);
        Assert.Equal("Все", shell.HarnessFilter);
        Assert.True(shell.HarnessFilters[0].IsSelected);
        Assert.True(groups[@"C:\work\site"].IsVisible);

        // Codex — видна только «site»; группа claude-сессий спрятана; это не поиск — дерево на месте
        shell.HarnessFilter = "codex";
        Assert.False(shell.IsSearching);
        Assert.True(groups[@"C:\work\site"].IsVisible);
        Assert.False(groups["p_1"].IsVisible);
        Assert.False(shell.HasNoResults);
        Assert.True(shell.HarnessFilters[2].IsSelected);
        Assert.False(shell.HarnessFilters[0].IsSelected);

        // Claude — site спрятан, дочерняя строка под родителем (depth 1), не распрямлена
        shell.SelectHarnessFilterCommand.Execute(shell.HarnessFilters[1]);
        Assert.Equal("claude", shell.HarnessFilter);
        Assert.False(groups[@"C:\work\site"].IsVisible);
        Assert.True(groups["p_1"].IsVisible);
        var child = groups["p_1"].Sessions.Single(session => session.SessionId == "s_child");
        Assert.Equal(1, child.Depth);
        Assert.False(child.IsHidden);

        // с поиском — «И»: фриланса у Codex нет, карточки — есть
        shell.SelectHarnessFilterCommand.Execute(shell.HarnessFilters[2]);
        shell.SearchText = "фрилан";
        Assert.True(shell.HasNoResults);
        shell.SearchText = "карточки";
        Assert.False(shell.HasNoResults);
        Assert.True(groups[@"C:\work\site"].IsVisible);
        Assert.Equal(0, groups[@"C:\work\site"].Sessions.Single().Depth); // поиск распрямляет, как раньше
        shell.ClearSearch();
        Assert.Equal("codex", shell.HarnessFilter); // очистка поиска фильтр не трогает
    }

    [Fact]
    public async Task ОдинХарнес_СегментовНет_ХарнесИсчез_ФильтрВсё()
    {
        await using var supervisor = SidebarSupervisor(s => s.On(Methods.SessionList, MixedList));
        await using var app = await PresentationTest.ConnectAsync(supervisor);
        var shell = app.Shell!;
        shell.HarnessFilter = "codex";
        Assert.False(shell.Projects.First(group => group.ProjectId == "p_1").IsVisible);

        supervisor.On(Methods.SessionList, SidebarList); // сессия Codex исчезла из списка
        await shell.RefreshAsync();
        Assert.Equal(["Все", "Claude Code"], shell.HarnessFilters.Select(option => option.Title).ToArray());
        Assert.Equal("Все", shell.HarnessFilter); // фильтровали тем, чего больше нет
        Assert.False(shell.ShowHarnessFilters); // один харнес — сегменты не нужны
        Assert.True(shell.Projects.First(group => group.ProjectId == "p_1").IsVisible);
        Assert.True(shell.HarnessFilters[0].IsSelected);
    }
}
