using Rharness.Presentation.Shell;

namespace Rharness.Presentation.Tests;

/// <summary>Dock (R0.6b): панели по реестру, порядок/видимость/«закреплено»/свёрнутость — в раскладке; меню «+»; перетаскивание через view-model.</summary>
public class DockViewModelTests
{
    [Fact]
    public void Панели_ПоРеестру_ПорядокИСостояниеПишутсяВРаскладку()
    {
        var store = new MemoryShellLayoutStore();
        var dock = new DockViewModel(new ShellLayoutSettings(store));
        Assert.Equal(["changes", "process", "processes", "context"], dock.Panels.Select(panel => panel.Key).ToArray()); // PanelCatalog
        Assert.True(dock.Panel("changes")!.IsShown);
        Assert.Null(store.Current?.Panels); // ещё ничего не меняли — файл не трогаем

        dock.Hide("changes");
        Assert.False(dock.Panel("changes")!.IsVisible);
        Assert.Equal(new PanelLayout("changes", false, true, false), store.Current!.Panels![0]);
        Assert.Equal(new PanelLayout("process", true, true, false), store.Current.Panels[1]);
        Assert.Equal(new PanelLayout("processes", true, true, false), store.Current.Panels[2]);
        Assert.Equal(new PanelLayout("context", true, true, false), store.Current.Panels[3]);

        dock.Panel("process")!.IsCollapsed = true; // «±» в шапке
        Assert.True(store.Current.Panels[1].Collapsed);

        dock.Move("process", "changes"); // перетащили «Процесс» выше «Изменений»
        Assert.Equal(["process", "changes", "processes", "context"], store.Current.Panels.Select(panel => panel.Key).ToArray());
    }

    [Fact]
    public void РаскладкаВосстанавливается_ИзМагазина_НовыеПанелиВКонец()
    {
        var store = new MemoryShellLayoutStore();
        store.Save(new ShellLayout(Panels: [new("process", true, false, true), new("ghost", false)]));
        var dock = new DockViewModel(new ShellLayoutSettings(store));
        Assert.Equal(["process", "changes", "processes", "context"], dock.Panels.Select(panel => panel.Key).ToArray()); // «ghost» не зарегистрирован — не рисуется; несохранённые — в конец
        var process = dock.Panel("process")!;
        Assert.True(process.IsTab); // откреплена — вкладка внизу
        Assert.False(process.IsShown);
        Assert.True(process.IsCollapsed);
        Assert.True(dock.Panel("changes")!.IsShown);

        dock.Hide("changes");
        var saved = store.Current!.Panels!;
        Assert.Equal(["process", "changes", "processes", "context"], saved.Select(panel => panel.Key).ToArray()); // «ghost» ушёл из файла
        Assert.Equal(new PanelLayout("process", true, false, true), saved[0]);
    }

    [Fact]
    public void МенюПлюс_ГалочкиВидимости_Закреплено_Потом()
    {
        var store = new MemoryShellLayoutStore();
        var dock = new DockViewModel(new ShellLayoutSettings(store));
        Assert.Equal(["Изменения", "Процесс", "Процессы и порты", "Контекст", "", "Закреплено", "Изменения", "Процесс", "Процессы и порты", "Контекст", "", "Файлы", "Git", "Браузер", "Терминал"],
            dock.Menu.Select(item => item.Title).ToArray());
        Assert.Equal([MenuEntryKind.Toggle, MenuEntryKind.Toggle, MenuEntryKind.Toggle, MenuEntryKind.Toggle, MenuEntryKind.Separator, MenuEntryKind.Heading,
                MenuEntryKind.Toggle, MenuEntryKind.Toggle, MenuEntryKind.Toggle, MenuEntryKind.Toggle, MenuEntryKind.Separator, MenuEntryKind.Later, MenuEntryKind.Later, MenuEntryKind.Later, MenuEntryKind.Later],
            dock.Menu.Select(item => item.Kind).ToArray());
        var files = dock.Menu[11];
        Assert.Equal(("позже", false, true), (files.Hint, files.IsClickable, files.IsEnabled)); // заглушка: тусклая, некликабельная, но не «выключена» — рисуется тусклой подписью

        dock.Menu[0].IsChecked = false; // сняли галочку «Изменения»
        Assert.False(dock.Panel("changes")!.IsVisible);
        Assert.False(dock.Menu[0].IsChecked);
        Assert.False(dock.Menu[6].IsEnabled); // «закреплено» скрытой панели не переключают
        Assert.False(store.Current!.Panels![0].Visible);

        dock.Show("changes"); // вернули из вида — галочка встала
        Assert.True(dock.Menu[0].IsChecked);
        Assert.True(dock.Menu[6].IsEnabled);

        dock.Menu[7].IsChecked = false; // открепили «Процесс»
        Assert.True(dock.Panel("process")!.IsTab);
        Assert.False(dock.Menu[7].IsChecked);
        Assert.False(store.Current.Panels[1].Pinned);
    }

    [Fact]
    public void Перетаскивание_МеткаИФиксация_ПорядокСохраняется()
    {
        var store = new MemoryShellLayoutStore();
        var dock = new DockViewModel(new ShellLayoutSettings(store));
        dock.StartDrag("process");
        Assert.True(dock.Panel("process")!.IsDragging);
        Assert.Same(dock.Panel("process"), dock.Dragging);
        Assert.False(dock.Panel("changes")!.IsDragging);
        dock.SetDropTarget("changes");
        Assert.True(dock.Panel("changes")!.IsDropBefore);
        Assert.False(dock.Panel("changes")!.IsDropAfter);
        Assert.Null(store.Current); // пока тянут — раскладку не пишут

        dock.EndDrag(false); // отпустили вне колонки — отмена
        Assert.False(dock.Panel("changes")!.IsDropBefore);
        Assert.Null(dock.Dragging);
        Assert.False(dock.Panel("process")!.IsDragging);
        Assert.Equal(["changes", "process", "processes", "context"], dock.Panels.Select(panel => panel.Key).ToArray());

        dock.StartDrag("process");
        dock.SetDropTarget("changes");
        dock.EndDrag(true);
        Assert.Equal(["process", "changes", "processes", "context"], dock.Panels.Select(panel => panel.Key).ToArray());
        Assert.Equal(["process", "changes", "processes", "context"], store.Current!.Panels!.Select(panel => panel.Key).ToArray());
        Assert.False(dock.Panel("process")!.IsDragging);

        dock.StartDrag("process");
        dock.SetDropTarget(null); // «в конец» — линия под последней показанной
        Assert.True(dock.Panel("context")!.IsDropAfter);
        dock.EndDrag(true);
        Assert.Equal(["changes", "processes", "context", "process"], dock.Panels.Select(panel => panel.Key).ToArray());
    }

    [Fact]
    public void Содержимое_РезолвитсяИзПанелейСессии_ИОбнуляетсяБезСессии()
    {
        var dock = new DockViewModel(new ShellLayoutSettings());
        Assert.Null(dock.Panel("changes")!.Content);
        var panels = new Session.SessionViewModel(null!, SynchronousDispatcher.Instance).Panels;
        dock.Attach(panels);
        Assert.Same(panels.Changes, dock.Panel("changes")!.Content);
        Assert.Same(panels.Process, dock.Panel("process")!.Content);
        Assert.Same(panels.Processes, dock.Panel("processes")!.Content);
        Assert.Same(panels.Context, dock.Panel("context")!.Content);
        dock.Attach(null);
        Assert.Null(dock.Panel("changes")!.Content);
    }
}
