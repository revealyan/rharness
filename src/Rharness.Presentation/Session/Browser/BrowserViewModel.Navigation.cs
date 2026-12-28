namespace Rharness.Presentation.Session.Browser;

/// <summary>Навигация панели «Браузер»: адрес → история вкладки → движок; ответ движка (адрес, title, конец загрузки) — во вкладку.</summary>
public sealed partial class BrowserViewModel
{
    /// <summary>Переход по адресу: без схемы — https (localhost/127.0.0.1/[::1] — http), пусто — домашняя.</summary>
    public void Navigate(string? input)
    {
        if (ActiveTab is not { } tab)
        {
            return;
        }

        Push(tab, Normalize(input));
        Show(tab);
    }

    /// <summary>Адрес как в адресной строке: без схемы — https, локальные хосты — http, пусто — домашняя.</summary>
    public static string Normalize(string? input)
    {
        var url = (input ?? string.Empty).Trim();
        if (url.Length == 0)
        {
            return HomeUrl;
        }

        if (url.Contains("://", StringComparison.Ordinal) || url.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
        {
            return url;
        }

        var host = url.Split('/', 2)[0].Split(':', 2)[0].ToLowerInvariant();
        var local = host is "localhost" or "127.0.0.1" or "0.0.0.0" or "[::1]";
        return (local ? "http://" : "https://") + url;
    }

    /// <summary>«Назад»/«вперёд» — по истории вкладки; движку — <c>Navigate</c> (работает и с заглушкой, и после пересоздания движка).</summary>
    public void GoBack()
    {
        if (ActiveTab is { CanGoBack: true } tab)
        {
            tab.Position--;
            Show(tab);
        }
    }

    public void GoForward()
    {
        if (ActiveTab is { CanGoForward: true } tab)
        {
            tab.Position++;
            Show(tab);
        }
    }

    public void Reload()
    {
        if (ActiveTab is { } tab)
        {
            Show(tab);
        }
    }

    public void Home() => Navigate(HomeUrl);

    /// <summary>Загрузить в движок страницу вкладки: домашнюю — HTML с плитками, прочую — адресом.</summary>
    private void Show(BrowserTabViewModel tab)
    {
        var url = tab.HistoryList[tab.Position]; // «назад»/«вперёд» — адрес записи, где стоит вкладка
        if (tab.Url != url)
        {
            tab.Title = BrowserTabTitles.Of(url); // подпись — по адресу, до события title от движка
        }

        tab.Url = url;
        tab.IsLoading = true;
        Address = tab.Url;
        if (tab.IsHome)
        {
            _engine.NavigateToString(BrowserHome.Html(Links), tab.Url);
        }
        else
        {
            _engine.Navigate(tab.Url);
        }
    }

    private static void Push(BrowserTabViewModel tab, string url)
    {
        var history = tab.HistoryList;
        if (tab.Position < history.Count - 1)
        {
            history.RemoveRange(tab.Position + 1, history.Count - tab.Position - 1); // с «вперёд» ушли — хвост сброшен
        }

        history.Add(url);
        tab.Position = history.Count - 1;
        tab.Url = url;
        tab.Title = BrowserTabTitles.Of(url);
    }

    /// <summary>Состояние движка — во вкладку и строку. Адрес, пришедший во время загрузки (редирект http → https), заменяет текущую
    /// запись истории; пришедший после (клик по ссылке на странице) — новая запись. Домашняя страница живёт своим адресом
    /// (<c>about:blank</c> от <c>NavigateToString</c> не принимается).</summary>
    private void OnEngineStateChanged(object? sender, EventArgs e)
    {
        if (ActiveTab is not { } tab)
        {
            return;
        }

        var url = _engine.Url;
        if (!tab.IsHome && url.Length > 0 && url != "about:blank" && url != tab.Url)
        {
            if (tab.IsLoading && _engine.IsLoading)
            {
                tab.HistoryList[tab.Position] = url;
                tab.Url = url;
            }
            else
            {
                Push(tab, url);
            }

            Address = url;
        }

        if (!tab.IsHome && _engine.Title is { Length: > 0 } title)
        {
            tab.Title = title;
        }

        tab.IsLoading = _engine.IsLoading;
        RefreshCommands();
    }
}
