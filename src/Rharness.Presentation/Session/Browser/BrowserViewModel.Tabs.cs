namespace Rharness.Presentation.Session.Browser;

/// <summary>Вкладки панели «Браузер»: новая вкладка — домашняя страница, закрытие — соседняя становится активной, последнюю не закрываем.</summary>
public sealed partial class BrowserViewModel
{
    /// <summary>Новая вкладка с домашней страницей — активна.</summary>
    public void NewTab()
    {
        var tab = new BrowserTabViewModel(this, HomeUrl);
        Tabs.Add(tab);
        ActiveTab = tab;
    }

    /// <summary>Закрыть вкладку; активной становится соседняя (правая, иначе левая). Последнюю не закрываем — «✕» панели прячет её.</summary>
    public void Close(BrowserTabViewModel tab)
    {
        var index = Tabs.IndexOf(tab);
        if (index < 0 || Tabs.Count <= 1)
        {
            return;
        }

        Tabs.RemoveAt(index);
        if (ReferenceEquals(_activeTab, tab))
        {
            ActiveTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        }
    }

    /// <summary>Сделать вкладку активной (клик по вкладке): её адрес в строке, страница — в движок.</summary>
    public void Select(BrowserTabViewModel tab)
    {
        if (Tabs.Contains(tab))
        {
            ActiveTab = tab;
            Show(tab);
        }
    }

    internal Task SelectAsync(BrowserTabViewModel tab)
    {
        Select(tab);
        return Task.CompletedTask;
    }

    internal Task CloseAsync(BrowserTabViewModel tab)
    {
        Close(tab);
        return Task.CompletedTask;
    }

}
