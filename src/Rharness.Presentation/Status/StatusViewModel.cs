using Rharness.Client;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Status;

/// <summary>
/// Статус-бар под композером (features 1.23–1.25, R0.4; 28 px, низ чата): подключение (точка + «локаль · child|standalone»),
/// лимиты аккаунта («5 часов 43% · неделя 29%», <see cref="LimitsViewModel"/>), автокомпакт («сожмётся на 80 %», а после
/// <c>compactBoundary</c> — «контекст сжат 25k → 2k» на <see cref="CompactNoticeDuration"/>) и контекст («42 %» из usage).
/// Данные — у сессии (<see cref="UsageViewModel"/>); здесь только текст и таймер заметки. В потоке UI.
/// </summary>
public sealed class StatusViewModel : ViewModelBase
{
    /// <summary>Как долго в статус-баре висит заметка о компакции.</summary>
    public static readonly TimeSpan CompactNoticeDuration = TimeSpan.FromSeconds(10);

    /// <summary>Порог автокомпакта харнеса (Claude Code) — константа, как в панели «Контекст».</summary>
    public const int AutoCompactPercent = ContextPanelViewModel.AutoCompactPercent;

    private readonly UsageViewModel _usage;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<TimeSpan, Task> _delay;
    private IDisposable? _limitsSubscription;
    private string? _compactNotice;
    private string _compactNoticeVersion = string.Empty;

    /// <param name="mode">Как подключены к супервизору (АДР-002) — из <see cref="SupervisorClient.Mode"/>, то же, что <c>supervisor/status.mode</c>.</param>
    public StatusViewModel(UsageViewModel usage, SupervisorMode mode, IUiDispatcher? dispatcher = null, Func<TimeSpan, Task>? delay = null)
    {
        _usage = usage;
        Mode = mode;
        _dispatcher = dispatcher ?? SynchronousDispatcher.Instance;
        _delay = delay ?? Task.Delay;
        usage.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(UsageViewModel.ContextText))
            {
                OnPropertyChanged(nameof(ContextText));
            }
        };
    }

    public SupervisorMode Mode { get; }

    /// <summary>«локаль · child» · «локаль · standalone»; сессия живёт, только пока канал есть (потеря — экран соединения,
    /// статус-бара в окне нет), поэтому точка подключения у живой сессии всегда зелёная.</summary>
    public string ConnectionText => "локаль · " + (Mode == SupervisorMode.Standalone ? "standalone" : "child");

    /// <summary>Лимиты аккаунта сессии; null — аккаунта нет (импортированная) или супервизор без <c>accounts.usage</c>.</summary>
    public LimitsViewModel? Limits { get; private set; }

    /// <summary>«5 часов 43% · неделя 29%»; нет данных — «лимиты: —».</summary>
    public string LimitsText => Limits is { HasWindows: true } limits ? limits.SummaryText : "лимиты: —";

    /// <summary>«автокомпакт 80 %».</summary>
    public string AutoCompactText => "автокомпакт " + AutoCompactPercent + " %";

    /// <summary>«контекст сжат 25k → 2k» после <c>compactBoundary</c>; пусто — заметки нет.</summary>
    public string? CompactNotice
    {
        get => _compactNotice;
        private set
        {
            if (Set(ref _compactNotice, value))
            {
                OnPropertyChanged(nameof(HasCompactNotice));
            }
        }
    }

    public bool HasCompactNotice => CompactNotice is not null;

    /// <summary>«42 %» из последнего usage; харнес не присылает — «контекст: —».</summary>
    public string ContextText => _usage.ContextText.Length > 0 ? "контекст " + _usage.ContextText : "контекст: —";

    /// <summary>Аккаунт сессии стал известен (старт, открытие): завести лимиты, спросить и подписаться на обновления.</summary>
    public void AttachAccount(string? accountId, SupervisorClient client)
    {
        _limitsSubscription?.Dispose();
        _limitsSubscription = null;
        Limits = null;
        OnPropertyChanged(nameof(LimitsText));
        if (string.IsNullOrEmpty(accountId) || client.Supervisor?.Capabilities.Contains("accounts.usage") != true)
        {
            return; // без аккаунта или старый супервизор — лимитов нет, не спрашиваем
        }

        Limits = new LimitsViewModel(accountId, _dispatcher);
        _limitsSubscription = Limits.Bind(client);
        OnPropertyChanged(nameof(LimitsText));
        _ = Limits.RefreshAsync(client);
        Limits.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(LimitsViewModel.SummaryText))
            {
                OnPropertyChanged(nameof(LimitsText));
            }
        };
    }

    /// <summary><c>compactBoundary</c>: заметка в статус-бар на <see cref="CompactNoticeDuration"/> (следующая заменяет предыдущую).</summary>
    public void OnCompacted(int? preTokens, int? postTokens)
    {
        var text = "контекст сжат " + (preTokens is { } pre ? Formatting.TokensShort(pre) : "—") + " → " + (postTokens is { } post ? Formatting.TokensShort(post) : "—");
        CompactNotice = text;
        var version = _compactNoticeVersion = text + Guid.NewGuid();
        _ = AutoClearAsync(version);
    }

    private async Task AutoClearAsync(string version)
    {
        await _delay(CompactNoticeDuration).ConfigureAwait(false);
        _dispatcher.Post(() =>
        {
            if (version == _compactNoticeVersion)
            {
                CompactNotice = null;
            }
        });
    }
}
