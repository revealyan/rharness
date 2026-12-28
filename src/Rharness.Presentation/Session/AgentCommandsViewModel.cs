using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Session;

/// <summary>
/// Меню команд сессии «⋯» в шапке чата (features 3.10, R0.6b): Прервать · Переименовать · Продолжить — команды самой
/// сессии; дальше — slash-команды из <c>session/commands</c> по capabilities харнеса (<c>/compact</c>, <c>/context</c>,
/// <c>/cost</c>, <c>/model</c>) — уходят харнесу сообщением (<c>session/command</c>), ответ событиями. Slash доступна, только
/// пока ход не идёт (иначе супервизор ответит SESSION_BUSY — тогда заметка <see cref="Note"/>, не ошибка композера).
/// Старый супервизор без <c>session/commands</c> — меню из трёх своих пунктов.
/// </summary>
public sealed class AgentCommandsViewModel : ViewModelBase
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private readonly SessionViewModel _session;
    private string? _note;

    public AgentCommandsViewModel(SupervisorClient client, IUiDispatcher dispatcher, SessionViewModel session)
    {
        _client = client;
        _dispatcher = dispatcher;
        _session = session;
        Menu = [];
        SetCommands([]);
        // доступность slash-команд зависит от хода и id сессии — меню должно узнать об изменении
        _session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SessionViewModel.IsRunning) || e.PropertyName == nameof(SessionViewModel.SessionId))
            {
                foreach (var command in _slash.Values)
                {
                    command.RaiseCanExecuteChanged();
                }
            }
        };
    }

    /// <summary>Пункты меню в порядке: свои команды · разделитель · slash-команды харнеса.</summary>
    public ObservableCollection<MenuItemViewModel> Menu { get; }

    /// <summary>Заметка рядом с меню: SESSION_BUSY (ход идёт) или NOT_SUPPORTED — на один показ, гаснет при следующей команде.</summary>
    public string? Note
    {
        get => _note;
        private set => Set(ref _note, value);
    }

    /// <summary>Команда slash-панели по id (для «Сжать» в панели «Контекст»); null — харнес её не даёт.</summary>
    public RharnessCommand? SlashCommand(string id) => _slash.GetValueOrDefault(id);

    private readonly Dictionary<string, RharnessCommand> _slash = new(StringComparer.Ordinal);

    /// <summary>Список харнеса получен (<c>session/commands</c>) — меню пересобирается; метод-команды (interrupt/rename/resume) не дублируются.</summary>
    public void SetCommands(IEnumerable<SessionCommandInfo> commands)
    {
        Menu.Clear();
        _slash.Clear();
        Add("Прервать", _session.InterruptCommand);
        Add("Переименовать", _session.BeginRenameCommand);
        Add("Продолжить", _session.ResumeCommand);
        Add("Перенести в новую сессию", _session.HandoffCommand); // features 7.3 (R0.5c/R0.4): саммари → новая с чистым контекстом
        var slash = commands.Where(command => command.Kind == SessionCommandKind.Slash).ToList();
        if (slash.Count > 0)
        {
            Menu.Add(MenuItemViewModel.Separator());
            foreach (var command in slash)
            {
                var run = new RharnessCommand(() => RunAsync(command.Id), () => !_session.IsRunning && _session.SessionId is not null, _dispatcher);
                _slash[command.Id] = run;
                Menu.Add(new MenuItemViewModel("/" + command.Id, MenuEntryKind.Action, run, HintOf(command.Args)));
            }
        }
    }

    /// <summary><c>session/commands</c>: что умеет харнес; MethodNotFound (старый супервизор) — тихо.</summary>
    public async Task RefreshAsync()
    {
        if (_client is null || _session.SessionId is not { } id)
        {
            return;
        }

        try
        {
            var result = await _client.Sessions.CommandsAsync(id).ConfigureAwait(false);
            _dispatcher.Post(() => SetCommands(result.Commands));
        }
        catch (RpcException e) when (e.Is(RpcErrorCode.MethodNotFound))
        {
            // старый супервизор — меню из своих пунктов
        }
        catch (Exception)
        {
            // меню команд — удобство; обрыв канала покажет себя в композере
        }
    }

    private void Add(string title, RharnessCommand command) => Menu.Add(new MenuItemViewModel(title, MenuEntryKind.Action, command));

    private async Task RunAsync(string id)
    {
        Note = null;
        try
        {
            await _client.Sessions.CommandAsync(_session.SessionId!, id).ConfigureAwait(false);
        }
        catch (RpcException e)
        {
            var text = e.Is(RpcErrorCode.SessionBusy)
                ? "Предыдущий ход ещё идёт — команда не отправлена."
                : ErrorText.Describe(e);
            _dispatcher.Post(() => Note = text);
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Note = ErrorText.Describe(e));
        }
    }

    private static string? HintOf(string? args) => args switch
    {
        null => null,
        "instructions" => "инструкции",
        "model" => "модель",
        _ => args,
    };
}
