using System.ComponentModel;
using Rharness.Client;

namespace Rharness.Presentation.Session;

/// <summary>
/// Содержимое панели, которое живёт, пока панель показана (панель «Процессы» держит подписку <c>process/watch</c>).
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
/// «Изменения», «Процесс», «Процессы и порты», «Контекст». Задачи стикера, команды агента и usage — на самой
/// <see cref="SessionViewModel"/>; здесь только то, что рисуется в колонке. Новая панель — <see cref="PanelCatalog"/> + здесь + DataTemplate.
/// </summary>
public sealed class SessionPanelsViewModel : ViewModelBase
{
    public SessionPanelsViewModel(SupervisorClient client, IUiDispatcher dispatcher, Func<string?> sessionId, UsageViewModel usage, AgentCommandsViewModel commands)
    {
        Changes = new ChangesCardViewModel();
        Process = new ProcessCardViewModel();
        Processes = new ProcessesViewModel(client, dispatcher, sessionId);
        Context = new ContextPanelViewModel(usage, commands);
    }

    public ChangesCardViewModel Changes { get; }

    public ProcessCardViewModel Process { get; }

    /// <summary>Дерево процессов и порты — живёт, пока панель показана (подписка process/watch).</summary>
    public ProcessesViewModel Processes { get; }

    /// <summary>Токены и «Сжать» (/compact).</summary>
    public ContextPanelViewModel Context { get; }

    /// <summary>Содержимое панели по ключу из <see cref="PanelCatalog"/>; незнакомый ключ — null (пустая панель).</summary>
    public object? Resolve(string key) => key switch
    {
        "changes" => Changes,
        "process" => Process,
        "processes" => Processes,
        "context" => Context,
        _ => null,
    };

    /// <summary>Id сессии сменился — подписка процессов переходит на новый id (если панель активна).</summary>
    public void OnSessionIdChanged() => Processes.Rebind();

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
