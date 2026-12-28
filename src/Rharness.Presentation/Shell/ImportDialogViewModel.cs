using System.Collections.ObjectModel;
using System.Text.Json;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Диалог «Импорт чужих сессий» (features 2.5, R0.4): кнопка внизу сайдбара → <c>foreign/list</c> (последние сверху,
/// поиск по имени и папке) → «Импортировать» → <c>foreign/import</c> → сессия открывается (<see cref="Imported"/> —
/// Shell обновляет список и открывает строку). Старый супервизор без <c>foreign/*</c> (METHOD_NOT_FOUND) — «Супервизор
/// не умеет…» текстом, диалог не пустой. Ошибка импорта — красной строкой. В потоке UI.
/// </summary>
public sealed class ImportDialogViewModel : ViewModelBase
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;
    private readonly List<ForeignSessionItemViewModel> _all = [];
    private bool _isOpen;
    private string _searchText = string.Empty;
    private string? _error;
    private bool _isLoading;
    private bool _isImporting;
    private ForeignSessionItemViewModel? _selected;
    private int _importedCount;

    /// <param name="harness">Чьи сессии перечисляем (пока один харнес — первый установленный; меняет <see cref="Harness"/>).</param>
    public ImportDialogViewModel(SupervisorClient client, IUiDispatcher dispatcher, string harness)
    {
        _client = client;
        _dispatcher = dispatcher;
        Harness = harness;
        CloseCommand = new RharnessCommand(() =>
        {
            Close();
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        RefreshCommand = new RharnessCommand(() => RefreshAsync(), () => !_isLoading, dispatcher);
        ImportCommand = new RharnessCommand(() => ImportAsync(), () => Selected is { Imported: false } && !_isImporting, dispatcher);
    }

    /// <summary>Харнес, чьё родное хранилище читаем (<c>claude</c>; Codex — R0.11).</summary>
    public string Harness { get; set; }

    /// <summary>Импорт удался — результат <c>foreign/import</c>: Shell обновляет список, открывает сессию, а при <see cref="ForeignImportResult.Truncated"/>
    /// показывает тост «последние 2 000 записей».</summary>
    public event Action<ForeignImportResult>? Imported;

    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    /// <summary>Строки после поиска.</summary>
    public ObservableCollection<ForeignSessionItemViewModel> Items { get; } = [];

    public bool HasItems => Items.Count > 0;

    /// <summary>Поиск по имени и папке без учёта регистра; пусто — все.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value))
            {
                ApplyFilter();
            }
        }
    }

    public ForeignSessionItemViewModel? Selected
    {
        get => _selected;
        set
        {
            if (Set(ref _selected, value))
            {
                ImportCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set => Set(ref _isLoading, value);
    }

    /// <summary>Сколько чужих сессий этого харнеса уже в нашей базе.</summary>
    public int ImportedCount
    {
        get => _importedCount;
        private set => Set(ref _importedCount, value);
    }

    public RharnessCommand CloseCommand { get; }

    public RharnessCommand RefreshCommand { get; }

    /// <summary><c>foreign/import</c> выбранной; уже импортированную не предлагает.</summary>
    public RharnessCommand ImportCommand { get; }

    /// <summary>Открыть диалог и прочитать список (старый супервизор — ошибка текстом).</summary>
    public async Task OpenAsync()
    {
        IsOpen = true;
        await RefreshAsync().ConfigureAwait(false);
    }

    public void Close() => IsOpen = false;

    public async Task RefreshAsync()
    {
        _dispatcher.Post(() => IsLoading = true);
        try
        {
            var list = await _client.Sessions.ForeignListAsync(Harness).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                _all.Clear();
                _all.AddRange(list.Sessions.Select(info => new ForeignSessionItemViewModel(info)));
                ImportedCount = list.ImportedCount;
                Error = null;
                ApplyFilter();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = ErrorText.Describe(e));
        }
        finally
        {
            _dispatcher.Post(() => IsLoading = false);
        }
    }

    public async Task ImportAsync()
    {
        if (Selected is not { Imported: false } selected)
        {
            return;
        }

        _dispatcher.Post(() => _isImporting = true);
        try
        {
            var result = await _client.Sessions.ForeignImportAsync(Harness, selected.NativeId).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                IsOpen = false;
                Imported?.Invoke(result);
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Error = DescribeImportError(e));
        }
        finally
        {
            _dispatcher.Post(() =>
            {
                _isImporting = false;
                ImportCommand.RaiseCanExecuteChanged();
            });
        }
    }

    /// <summary>Ошибка импорта: файл чужой сессии исчез между списком и импортом (-32602 <c>nativeId notFound</c>) — по-русски; прочее — <see cref="ErrorText.Describe"/>.</summary>
    private static string DescribeImportError(Exception error) =>
        error is RpcException { Code: (int)RpcErrorCode.InvalidParams } rpc
        && rpc.Details is { ValueKind: JsonValueKind.Object } details
        && details.TryGetProperty("field", out var field) && field.ValueKind == JsonValueKind.String && field.GetString() == "nativeId"
            ? "Чужая сессия не найдена в родном хранилище — возможно, файл удалён. Обновите список."
            : ErrorText.Describe(error);

    private void ApplyFilter()
    {
        var query = SearchText.Trim();
        var shown = _all.Where(item => item.Matches(query)).ToList();
        Items.Clear();
        foreach (var item in shown)
        {
            Items.Add(item);
        }

        OnPropertyChanged(nameof(HasItems));
        if (Selected is null || !shown.Contains(Selected))
        {
            Selected = shown.FirstOrDefault();
        }
    }
}
