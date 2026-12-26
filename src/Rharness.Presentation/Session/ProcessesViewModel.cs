using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Панель «Процессы и порты» (features 3.8, R0.6b): пока панель показана — подписка <c>process/watch</c> (снимки
/// <c>process/snapshot</c> каждые 2 с), при открытии — разовые <c>process/list</c> и <c>ports/list</c>, при скрытии —
/// <c>process/unwatch</c>. Дерево строит по <c>parentPid</c> (плоский список супервизора), корень — процесс, чьего родителя
/// в списке нет. Смерть харнеса и смена id сессии (перезапуск, продолжение) гасят подписку. Строки — <see cref="ProcessRowViewModel"/>.
/// </summary>
public sealed class ProcessesViewModel : ViewModelBase, IPanelActivation
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<string?> _sessionId;
    private bool _active;
    private string? _watched;
    private int _generation;
    private string _statusText = "Снимаем…";

    public ProcessesViewModel(SupervisorClient client, IUiDispatcher dispatcher, Func<string?> sessionId)
    {
        _client = client;
        _dispatcher = dispatcher;
        _sessionId = sessionId;
        if (client is null)
        {
            return; // view-model без канала (тесты)
        }

        client.ProcessSnapshot += snapshot =>
        {
            if (_active && snapshot.SessionId == _watched)
            {
                _dispatcher.Post(() => Apply(snapshot.Processes, snapshot.Ports, snapshot.At));
            }
        };
    }

    public ObservableCollection<ProcessRowViewModel> Rows { get; } = [];

    public ObservableCollection<PortRowViewModel> Ports { get; } = [];

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public DateTime? SnapshotAt { get; private set; }

    /// <summary>Панель показана (и не свернута) — первый снимок и подписка.</summary>
    public void Activate()
    {
        if (_active)
        {
            return;
        }

        _active = true;
        _ = StartAsync(++_generation);
    }

    /// <summary>Панель скрыта, свернута или ушла из колонки — подписку гасим (в супервизоре без подписок нет таймеров).</summary>
    public void Deactivate()
    {
        _active = false;
        _generation++;
        StopWatching();
    }

    /// <summary>Id сессии сменился (перезапуск, продолжение) — заново с новым id, если панель активна.</summary>
    public void Rebind()
    {
        if (_active)
        {
            Deactivate();
            Activate();
        }
    }

    /// <summary>Харнес умер: снимки больше не придут, дерево остаётся как было.</summary>
    public void Stop()
    {
        _active = false;
        _generation++;
        StopWatching();
        StatusText = "Процесс харнеса умер";
    }

    /// <summary>Чистый контекст (новая сессия) — дерево пустое.</summary>
    public void Reset()
    {
        Rows.Clear();
        Ports.Clear();
        SnapshotAt = null;
        StatusText = "Снимаем…";
    }

    private async Task StartAsync(int generation)
    {
        if (_client is null || _sessionId() is not { } id)
        {
            StatusText = "—";
            return;
        }

        try
        {
            var processes = await _client.Processes.ListAsync(id).ConfigureAwait(false);
            var ports = await _client.Processes.PortsAsync(id).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    Apply(processes.Processes, ports.Ports, DateTime.UtcNow);
                }
            });
            await _client.Processes.WatchAsync(id, 2000).ConfigureAwait(false);
            if (generation != _generation)
            {
                await UnwatchAsync(id).ConfigureAwait(false); // пока подписывались, панель скрыли
                return;
            }

            _watched = id;
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                if (generation == _generation)
                {
                    StatusText = Describe(e);
                }
            });
        }
    }

    private static string Describe(Exception e) => e is RpcException rpc && rpc.Is(RpcErrorCode.NotSupported)
        ? "Процессы недоступны на этой системе"
        : e is RpcException died && (died.Is(RpcErrorCode.ProcessDied) || died.Is(RpcErrorCode.SessionNotFound))
            ? "Процесс харнеса умер"
            : ErrorText.Describe(e);

    private void StopWatching()
    {
        if (_watched is { } id)
        {
            _watched = null;
            _ = UnwatchAsync(id);
        }
    }

    private async Task UnwatchAsync(string id)
    {
        try
        {
            await _client.Processes.UnwatchAsync(id).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // канал уже закрыт или сессии нет — подписка погаснет сама
        }
    }

    /// <summary>Снимок → дерево по parentPid (дети — в порядке списка), порты списком.</summary>
    public void Apply(ProcessInfo[] processes, PortInfo[] ports, DateTime at)
    {
        var pids = processes.Select(process => process.Pid).ToHashSet();
        Rows.Clear();
        foreach (var root in processes.Where(process => process.ParentPid is not { } parent || !pids.Contains(parent)))
        {
            Walk(root, 0);
        }

        Ports.Clear();
        foreach (var port in ports)
        {
            Ports.Add(new PortRowViewModel(port));
        }

        SnapshotAt = at;
        StatusText = $"{Formatting.Count(processes.Length, "процесс", "процесса", "процессов")} · {Formatting.Count(ports.Length, "порт", "порта", "портов")}";
        OnPropertyChanged(nameof(SnapshotAt));
        return;

        void Walk(ProcessInfo process, int depth)
        {
            Rows.Add(new ProcessRowViewModel(process, depth));
            foreach (var child in processes.Where(candidate => candidate.ParentPid == process.Pid))
            {
                Walk(child, depth + 1);
            }
        }
    }
}
