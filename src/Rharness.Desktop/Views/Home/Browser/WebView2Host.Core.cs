using Microsoft.Web.WebView2.Core;

namespace Rharness.Desktop.Views.Home.Browser;

/// <summary>
/// Операции <see cref="IBrowserEngine"/> поверх CoreWebView2 и подписка на его события (адрес, title, конец загрузки, история).
/// Домашняя страница — <c>NavigateToString</c> (origin about:blank): её адрес (<c>about:home</c>) держим сами, <c>about:blank</c>
/// от движка не принимаем, пока не пришла другая навигация.
/// </summary>
public sealed partial class WebView2Host
{
    private bool _home;

    public void Navigate(string url)
    {
        _home = false;
        _homeHtml = null;
        _url = url;
        _title = null;
        _isLoading = true;
        if (_core is { } core)
        {
            core.Navigate(url);
        }

        Changed();
    }

    public void NavigateToString(string html, string url)
    {
        _home = true;
        _homeHtml = html;
        _url = url;
        _title = null;
        _isLoading = true;
        if (_core is { } core)
        {
            core.NavigateToString(html);
        }

        Changed();
    }

    public void GoBack()
    {
        if (_core is { CanGoBack: true } core)
        {
            _home = false;
            core.GoBack();
        }
    }

    public void GoForward()
    {
        if (_core is { CanGoForward: true } core)
        {
            _home = false;
            core.GoForward();
        }
    }

    public void Reload()
    {
        if (_core is not { } core)
        {
            return;
        }

        if (_home && _homeHtml is { } html)
        {
            core.NavigateToString(html);
        }
        else
        {
            core.Reload();
        }
    }

    public Task<string> Execute(string javaScript) => _core?.ExecuteScriptAsync(javaScript) ?? Task.FromResult("null");

    public void SetVisible(bool visible)
    {
        _isVisible = visible;
        if (_controller is { } controller)
        {
            controller.IsVisible = visible; // скрытая страница не рисуется (CPU/GPU движка в простое)
        }
    }

    private void AttachCore(CoreWebView2 core)
    {
        core.NavigationStarting += OnNavigationStarting;
        core.SourceChanged += OnSourceChanged;
        core.DocumentTitleChanged += OnDocumentTitleChanged;
        core.NavigationCompleted += OnNavigationCompleted;
        core.HistoryChanged += OnHistoryChanged;
    }

    private void DetachCore()
    {
        if (_core is not { } core)
        {
            return;
        }

        core.NavigationStarting -= OnNavigationStarting;
        core.SourceChanged -= OnSourceChanged;
        core.DocumentTitleChanged -= OnDocumentTitleChanged;
        core.NavigationCompleted -= OnNavigationCompleted;
        core.HistoryChanged -= OnHistoryChanged;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        _isLoading = true;
        Changed();
    }

    private void OnSourceChanged(object? sender, CoreWebView2SourceChangedEventArgs e)
    {
        if (!_home && _core?.Source is { Length: > 0 } source && source != "about:blank")
        {
            _url = source; // редиректы и клики по ссылкам — view-model решает, запись это или замена
        }

        Changed();
    }

    private void OnDocumentTitleChanged(object? sender, object e)
    {
        if (!_home)
        {
            _title = _core?.DocumentTitle;
        }

        Changed();
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        _isLoading = false;
        if (!_home)
        {
            _title = _core?.DocumentTitle;
            if (_core?.Source is { Length: > 0 } source && source != "about:blank")
            {
                _url = source;
            }
        }

        Changed();
    }

    private void OnHistoryChanged(object? sender, object e) => Changed();
}
