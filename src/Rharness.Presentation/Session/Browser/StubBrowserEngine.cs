namespace Rharness.Presentation.Session.Browser;

/// <summary>
/// Заглушка движка: страниц не показывает, но помнит адрес, заголовок и историю «назад/вперёд» — view-model и панель
/// работают как с настоящим (headless-тесты, не-Windows, нет WebView2 Runtime). Заголовок страницы — имя хоста
/// (для <see cref="BrowserViewModel.HomeUrl"/> — «Домашняя страница»).
/// </summary>
public sealed class StubBrowserEngine : IBrowserEngine
{
    public const string DefaultReason = "Браузер показывается только в окне Windows с WebView2 Runtime.";

    private readonly List<string> _history = [];
    private int _position = -1;
    private string _url = string.Empty;
    private string? _title;

    public StubBrowserEngine(string? unavailableReason = DefaultReason, string? helpUrl = null)
    {
        UnavailableReason = unavailableReason;
        UnavailableHelpUrl = helpUrl;
    }

    public bool IsAvailable => false;

    public string? UnavailableReason { get; }

    public string? UnavailableHelpUrl { get; }

    public string Url => _url;

    public string? Title => _title;

    public bool IsLoading => false;

    public bool CanGoBack => _position > 0;

    public bool CanGoForward => _position >= 0 && _position < _history.Count - 1;

    public event EventHandler? StateChanged;

    public void Navigate(string url)
    {
        var target = url.Trim();
        if (target.Length == 0)
        {
            target = BrowserViewModel.HomeUrl;
        }

        Show(target, TitleOf(target));
    }

    public void NavigateToString(string html, string url) => Show(url, url == BrowserViewModel.HomeUrl ? "Домашняя страница" : url);

    public void GoBack()
    {
        if (!CanGoBack)
        {
            return;
        }

        _position--;
        Show(_history[_position], null, push: false);
    }

    public void GoForward()
    {
        if (!CanGoForward)
        {
            return;
        }

        _position++;
        Show(_history[_position], null, push: false);
    }

    public void Reload() => Show(_url, null, push: false);

    public Task<string> Execute(string javaScript) => Task.FromResult("null");

    public void SetVisible(bool visible)
    {
    }

    public void Dispose()
    {
    }

    private static string TitleOf(string url) => url == BrowserViewModel.HomeUrl
        ? "Домашняя страница"
        : Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;

    private void Show(string url, string? title, bool push = true)
    {
        if (push)
        {
            if (_position < _history.Count - 1)
            {
                _history.RemoveRange(_position + 1, _history.Count - _position - 1);
            }

            _history.Add(url);
            _position = _history.Count - 1;
        }

        _url = url;
        _title = title ?? TitleOf(url);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
