using System.Collections.ObjectModel;
using Rharness.Protocol;

namespace Rharness.Presentation.Session.Browser;

/// <summary>Плитка домашней страницы: локальный порт сессии → <c>http://localhost:&lt;порт&gt;</c>; подпись — процесс, который слушает.</summary>
public sealed record BrowserLink(string Title, string Url, string Detail);

/// <summary>
/// Активация панели и порты: пока панель показана, при открытии и «перезагрузить» на домашней — разовый <c>ports/list</c> сессии,
/// TCP-порты без повторов → <see cref="Links"/> (плитки домашней страницы и списком в заглушке движка). Скрытие панели —
/// движку <c>SetVisible(false)</c> (страница не рисуется).
/// </summary>
public sealed partial class BrowserViewModel
{
    private int _portsRequest;

    public ObservableCollection<BrowserLink> Links { get; } = [];

    public void Activate()
    {
        _isVisible = true;
        _engine.SetVisible(true);
        _ = RefreshPortsAsync();
    }

    public void Deactivate()
    {
        _isVisible = false;
        _engine.SetVisible(false);
    }

    /// <summary>
    /// Порты сессии → плитки (через UI-поток). Ответы сверяются с номером запроса: устаревший игнорируется. Если открыта
    /// домашняя — перерисовывается с новыми плитками. Ошибка супервизора — тихо (плитки остаются прежними).
    /// </summary>
    public Task RefreshPortsAsync() => RefreshPortsCoreAsync(++_portsRequest);

    private async Task RefreshPortsCoreAsync(int request)
    {
        IReadOnlyList<BrowserLink> links;
        try
        {
            var ports = await _client.Processes.PortsAsync(_sessionId()).ConfigureAwait(false);
            links = LinksOf(ports.Ports);
        }
        catch (Exception)
        {
            return;
        }

        _dispatcher.Post(() =>
        {
            if (request != _portsRequest)
            {
                return;
            }

            Links.Clear();
            foreach (var link in links)
            {
                Links.Add(link);
            }

            if (ActiveTab is { IsHome: true } home)
            {
                Show(home); // домашняя открыта — плитки обновились
            }
        });
    }

    /// <summary>TCP-порты без повторов по номеру, по возрастанию: «node.exe» → <c>http://localhost:3000</c>, подпись «3000 · node.exe».</summary>
    public static IReadOnlyList<BrowserLink> LinksOf(IEnumerable<PortInfo> ports) =>
        ports
            .Where(port => port.Protocol == PortProtocol.Tcp)
            .DistinctBy(port => port.Port)
            .OrderBy(port => port.Port)
            .Select(port =>
            {
                var name = port.Name is { Length: > 0 } process ? Path.GetFileName(process) : "порт";
                return new BrowserLink(name, $"http://localhost:{port.Port}", $"{port.Port} · {name}");
            })
            .ToList();
}
