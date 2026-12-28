using Rharness.Presentation.Session.Browser;

namespace Rharness.Presentation.Tests;

public sealed partial class BrowserViewModelTests
{
    /// <summary>Движок-фейк: помнит адреса и HTML, «отдаёт» события как WebView2 (адрес → конец загрузки с title).</summary>
    internal sealed class FakeEngine : IBrowserEngine
    {
        public bool IsAvailable => true;

        public string? UnavailableReason => null;

        public string? UnavailableHelpUrl => null;

        public string Url { get; private set; } = string.Empty;

        public string? Title { get; private set; }

        public bool IsLoading { get; private set; }

        public bool CanGoBack => false;

        public bool CanGoForward => false;

        public bool? Visible { get; private set; }

        public List<string> Visits { get; } = [];

        public string Html { get; private set; } = string.Empty;

        public int HomeLoads { get; private set; }

        public event EventHandler? StateChanged;

        public void Navigate(string url)
        {
            Visits.Add(url);
            Url = url;
            IsLoading = true;
            Changed();
        }

        public void NavigateToString(string html, string url)
        {
            Html = html;
            Url = url;
            HomeLoads++;
            Changed();
        }

        public void Redirect(string to)
        {
            Url = to;
            Changed();
        }

        public void Blank()
        {
            Url = "about:blank";
            Changed();
        }

        public void Click(string url)
        {
            Url = url;
            IsLoading = true;
            Changed();
        }

        public void Finish(string title)
        {
            Title = title;
            IsLoading = false;
            Changed();
        }

        public void GoBack() => throw new NotSupportedException();

        public void GoForward() => throw new NotSupportedException();

        public void Reload() => throw new NotSupportedException();

        public Task<string> Execute(string javaScript) => Task.FromResult("null");

        public void SetVisible(bool visible) => Visible = visible;

        public void Dispose()
        {
        }

        private void Changed() => StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
