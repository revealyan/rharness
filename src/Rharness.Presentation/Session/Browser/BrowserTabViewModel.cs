using System.Windows.Input;

namespace Rharness.Presentation.Session.Browser;

/// <summary>
/// Вкладка панели «Браузер»: заголовок — title страницы (у домашней — «Домашняя страница»), адрес и своя история
/// «назад/вперёд» (адреса с позицией — живёт здесь, чтобы пережить переключение вкладок: движок один, при возврате
/// на вкладку страница загружается заново по <see cref="Url"/>). Команды — через владельца (<see cref="BrowserViewModel"/>).
/// </summary>
public sealed class BrowserTabViewModel : ViewModelBase
{
    private readonly List<string> _history = [];
    private string _url;
    private string _title;
    private bool _isActive;
    private bool _isLoading;

    internal BrowserTabViewModel(BrowserViewModel owner, string url)
    {
        _url = url;
        _title = BrowserTabTitles.Of(url);
        ActivateCommand = new RharnessCommand(() => owner.SelectAsync(this));
        CloseCommand = new RharnessCommand(() => owner.CloseAsync(this));
        _history.Add(url);
    }

    /// <summary>Адрес вкладки (<c>about:home</c> — домашняя страница).</summary>
    public string Url
    {
        get => _url;
        internal set
        {
            if (Set(ref _url, value))
            {
                RaiseChanged(nameof(IsHome));
            }
        }
    }

    /// <summary>Заголовок страницы (title документа) — подпись вкладки.</summary>
    public string Title
    {
        get => _title;
        internal set => Set(ref _title, value);
    }

    /// <summary>Активная вкладка — её страница в движке, адрес в строке.</summary>
    public bool IsActive
    {
        get => _isActive;
        internal set => Set(ref _isActive, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        internal set => Set(ref _isLoading, value);
    }

    /// <summary>Домашняя страница (<see cref="BrowserViewModel.HomeUrl"/>).</summary>
    public bool IsHome => Url == BrowserViewModel.HomeUrl;

    /// <summary>Команда: сделать вкладку активной.</summary>
    public ICommand ActivateCommand { get; }

    /// <summary>Команда: закрыть вкладку.</summary>
    public ICommand CloseCommand { get; }

    /// <summary>История адресов вкладки (текущая запись — <see cref="Position"/>); ведёт <see cref="BrowserViewModel"/>.</summary>
    public IReadOnlyList<string> History => _history;

    internal List<string> HistoryList => _history;

    internal int Position { get; set; }

    internal bool CanGoBack => Position > 0;

    internal bool CanGoForward => Position >= 0 && Position < _history.Count - 1;
}

/// <summary>Подпись вкладки до события title: хост адреса, у домашней — «Домашняя страница».</summary>
public static class BrowserTabTitles
{
    public static string Of(string url) => url == BrowserViewModel.HomeUrl
        ? "Домашняя страница"
        : Uri.TryCreate(url, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host) ? uri.Host : url;
}
