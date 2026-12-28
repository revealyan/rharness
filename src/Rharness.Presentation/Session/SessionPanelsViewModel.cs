using System.ComponentModel;
using Rharness.Client;
using Rharness.Presentation.Session.Browser;

namespace Rharness.Presentation.Session;

/// <summary>
/// Содержимое панели, которое живёт, пока панель показана (панели «Процессы» и «Файлы» держат подписки watch).
/// <see cref="Activate"/> — панель в колонке и видима (или открыта вкладкой), <see cref="Deactivate"/> — скрыта, свёрнута,
/// ушла из колонки или сменилась сессия. Вызывает вид (<c>DockPanelView</c>) по эффективной видимости.
/// </summary>
public interface IPanelActivation
{
    void Activate();

    void Deactivate();
}

/// <summary>Содержимое панели с подзаголовком для шапки («за ход · 2 файла»): <see cref="Subtitle"/> меняется — уведомляет.</summary>
public interface IPanelSubtitle
{
    string? Subtitle { get; }
}

/// <summary>
/// Панели dock активной сессии (R0.6b; вместо «карточек»): содержимое по ключу дескриптора (<see cref="Resolve"/>):
/// «Изменения», «Процесс», «Процессы и порты», «Контекст», «Файлы» и «Git» (R0.7b — по папке проекта сессии: у черновика
/// это чип «Проект» композера, у запущенной — <c>cwd</c>), «Браузер» (R0.9a, features 3.7 — вкладки своей сессии). Новая панель —
/// <see cref="PanelCatalog"/> + здесь + DataTemplate.
/// </summary>
public sealed class SessionPanelsViewModel : ViewModelBase
{
    private readonly Func<string?> _projectPath;
    private string? _panelsProject;

    public SessionPanelsViewModel(SupervisorClient client, IUiDispatcher dispatcher, Func<string?> sessionId, Func<string?> projectPath, UsageViewModel usage, AgentCommandsViewModel commands, IExternalFiles? external = null)
    {
        _projectPath = projectPath;
        Changes = new ChangesCardViewModel();
        Process = new ProcessCardViewModel();
        Processes = new ProcessesViewModel(client, dispatcher, sessionId);
        Context = new ContextPanelViewModel(usage, commands);
        external ??= ProcessExternalFiles.Instance;
        Files = new FilesViewModel(client, dispatcher, projectPath, external.Open);
        Git = new GitViewModel(client, dispatcher, projectPath);
        Browser = new BrowserViewModel(client, dispatcher, sessionId);
    }

    public ChangesCardViewModel Changes { get; }

    public ProcessCardViewModel Process { get; }

    /// <summary>Дерево процессов и порты — живёт, пока панель показана (подписка process/watch).</summary>
    public ProcessesViewModel Processes { get; }

    /// <summary>Токены и «Сжать» (/compact).</summary>
    public ContextPanelViewModel Context { get; }

    /// <summary>Дерево проекта и просмотр файла (features 3.5) — подписка files/watch, пока панель показана.</summary>
    public FilesViewModel Files { get; }

    /// <summary>Статус, Changes/Staged с диффом, история, ветки (features 3.6) — только чтение.</summary>
    public GitViewModel Git { get; }

    /// <summary>Встроенный браузер (features 3.7, R0.9a): вкладки и адреса своей сессии; движок подключает вид (WebView2 в окне).</summary>
    public BrowserViewModel Browser { get; }

    /// <summary>Содержимое панели по ключу из <see cref="PanelCatalog"/>; незнакомый ключ — null (пустая панель).</summary>
    public object? Resolve(string key) => key switch
    {
        "changes" => Changes,
        "process" => Process,
        "processes" => Processes,
        "context" => Context,
        "files" => Files,
        "git" => Git,
        "browser" => Browser,
        _ => null,
    };

    /// <summary>Id сессии сменился — подписка процессов переходит на новый id (если панель активна).</summary>
    public void OnSessionIdChanged() => Processes.Rebind();

    /// <summary>Папка проекта сессии сменилась (старт черновика, ввод пути в чипе) — дерево файлов и git заново; тот же путь — ничего.</summary>
    public void OnProjectPathChanged()
    {
        var project = _projectPath();
        if (project == _panelsProject)
        {
            return;
        }

        _panelsProject = project;
        Files.Rebind();
        Git.Rebind();
    }

    /// <summary>Харнес умер — снимки процессов больше не придут.</summary>
    public void OnHarnessExited() => Processes.Stop();

    /// <summary>Чистый контекст (новая сессия) — панели заново.</summary>
    public void Reset()
    {
        Changes.BeginTurn();
        Process.Reset();
        Processes.Reset();
    }
}
