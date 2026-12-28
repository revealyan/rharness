using System.Net;
using System.Text;

namespace Rharness.Presentation.Session.Browser;

/// <summary>
/// Домашняя страница панели «Браузер» (<c>about:home</c>): HTML строкой в сборке (без файлов), тёмная палитра «Стекла», заголовок
/// rharness и плитки локальных портов сессии (<see cref="BrowserLink"/> — «быстрые ссылки»). Движку отдаётся
/// <c>NavigateToString</c> (origin about:blank, адрес в строке — <c>about:home</c>).
/// </summary>
public static class BrowserHome
{
    private const string Template =
        """
        <!doctype html>
        <html lang="ru"><head><meta charset="utf-8"><title>rharness</title>
        <style>
          :root { color-scheme: dark; }
          body { margin: 0; padding: 32px 28px; background: #14161b; color: #e6e8ee;
                 font: 14px/1.5 "Inter", "Segoe UI", system-ui, sans-serif; }
          h1 { margin: 0 0 4px; font-size: 20px; font-weight: 600; letter-spacing: .2px; }
          h1 span { color: #8a90a0; font-weight: 400; font-size: 13px; margin-left: 10px; }
          p.lead { margin: 0 0 22px; color: #8a90a0; font-size: 13px; }
          .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(168px, 1fr)); gap: 10px; }
          a.tile { display: block; padding: 12px 14px; border-radius: 10px; background: #1d2027; border: 1px solid #2a2e38;
                   color: inherit; text-decoration: none; transition: background .15s, border-color .15s; }
          a.tile:hover { background: #262a33; border-color: #3a4050; }
          a.tile b { display: block; font-weight: 600; font-size: 14px; }
          a.tile small { display: block; color: #8a90a0; font: 12px/1.4 "JetBrains Mono", Consolas, monospace; margin-top: 2px; word-break: break-all; }
          .empty { color: #8a90a0; font-size: 13px; padding: 12px 0; }
          footer { margin-top: 28px; color: #5c6272; font-size: 12px; }
        </style></head>
        <body>
          <h1>rharness <span>браузер</span></h1>
          <p class="lead">Локальные порты сессии — быстрые ссылки. Адрес — в строке сверху.</p>
          {{TILES}}
          <footer>Логины и куки сохраняются в профиле rharness между запусками.</footer>
        </body></html>
        """;

    /// <summary>HTML домашней страницы с плитками <paramref name="links"/> (без портов — подсказка, как их получить).</summary>
    public static string Html(IEnumerable<BrowserLink> links)
    {
        var tiles = new StringBuilder();
        var any = false;
        foreach (var link in links)
        {
            any = true;
            tiles.Append("<a class=\"tile\" href=\"").Append(WebUtility.HtmlEncode(link.Url))
                .Append("\"><b>").Append(WebUtility.HtmlEncode(link.Title))
                .Append("</b><small>").Append(WebUtility.HtmlEncode(link.Detail)).Append("</small></a>");
        }

        return Template.Replace("{{TILES}}", any
            ? "<div class=\"grid\">" + tiles + "</div>"
            : "<div class=\"empty\">Пока нет локальных портов — запустите dev-сервер в сессии, и он появится здесь плиткой.</div>", StringComparison.Ordinal);
    }
}
