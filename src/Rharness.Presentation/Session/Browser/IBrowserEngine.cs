namespace Rharness.Presentation.Session.Browser;

/// <summary>
/// Движок страниц панели «Браузер» (features 3.7, R0.9a): показывает страницу и сообщает о ней. В окне Windows его реализует
/// <c>WebView2Host</c> (Desktop: CoreWebView2 в дочернем HWND через NativeControlHost); в headless-тестах, не на Windows и без
/// установленного runtime — <see cref="StubBrowserEngine"/>. Presentation знает только этот интерфейс (арх-тест).
/// История «назад/вперёд» держит <see cref="BrowserViewModel"/> (по вкладке — вкладки переключаются повторной навигацией),
/// методы <see cref="GoBack"/>/<see cref="GoForward"/> движка — его собственная история текущей страницы.
/// </summary>
public interface IBrowserEngine : IDisposable
{
    /// <summary>true — страницы показываются (WebView2 создан или будет создан при подключении к окну).</summary>
    bool IsAvailable { get; }

    /// <summary>Почему страницы не показываются («Нужен WebView2 Runtime — установить»); null — доступен.</summary>
    string? UnavailableReason { get; }

    /// <summary>Ссылка на установку/решение проблемы причины <see cref="UnavailableReason"/>; null — нет.</summary>
    string? UnavailableHelpUrl { get; }

    /// <summary>Адрес показанной страницы (<c>about:home</c> — домашняя из <see cref="BrowserViewModel.HomeUrl"/>).</summary>
    string Url { get; }

    string? Title { get; }

    bool IsLoading { get; }

    bool CanGoBack { get; }

    bool CanGoForward { get; }

    /// <summary>Что-то из <see cref="Url"/>/<see cref="Title"/>/<see cref="IsLoading"/>/<see cref="CanGoBack"/>/<see cref="CanGoForward"/> изменилось — в UI-потоке.</summary>
    event EventHandler? StateChanged;

    /// <summary>Переход по адресу (http/https/about); пустой — домашняя страница.</summary>
    void Navigate(string url);

    /// <summary>Показать HTML как страницу с адресом <paramref name="url"/> (домашняя: <see cref="BrowserViewModel.HomeUrl"/>).</summary>
    void NavigateToString(string html, string url);

    void GoBack();

    void GoForward();

    void Reload();

    /// <summary>Выполнить JavaScript на странице, результат — JSON-строка (для R0.9b; в R0.9a не вызывается).</summary>
    Task<string> Execute(string javaScript);

    /// <summary>Панель показана/скрыта: скрытая страница не рисуется (экономия CPU/GPU движка).</summary>
    void SetVisible(bool visible);
}
