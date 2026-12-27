using System.Collections.ObjectModel;
using System.ComponentModel;
using Rharness.Presentation.Session;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Правая колонка как dock (features 3.1, R0.6b): панели по реестру <see cref="PanelCatalog"/>, порядок и состояние —
/// раскладка (<see cref="ShellLayoutSettings.SetPanels"/>), содержимое — <see cref="SessionPanelsViewModel"/> активной
/// сессии (<see cref="Attach"/>). Меню «+» (<see cref="Menu"/>): галочки видимости, «Закреплено», «позже». Перетаскивание:
/// вид захватывает указатель за шапку (образец BD2), здесь — <see cref="StartDrag"/> → <see cref="SetDropTarget"/> →
/// <see cref="EndDrag"/>, раскладка меняется только на отпускании.
/// </summary>
public sealed class DockViewModel : ViewModelBase
{
    private readonly ShellLayoutSettings _layout;
    private readonly Dictionary<string, (MenuItemViewModel Visible, MenuItemViewModel Pinned)> _menuItems = new(StringComparer.Ordinal);
    private string? _dropBeforeKey;
    private bool _hasDropTarget;
    private DockPanelViewModel? _dragging;

    public DockViewModel(ShellLayoutSettings layout)
    {
        _layout = layout;
        var saved = layout.Panels.ToDictionary(panel => panel.Key, StringComparer.Ordinal);
        var catalog = PanelCatalog.Panels.ToDictionary(panel => panel.Key, StringComparer.Ordinal);
        // порядок: сохранённые (из зарегистрированных) как в файле, новые панели — в конец с дефолтом
        var order = saved.Keys.Where(catalog.ContainsKey).Concat(catalog.Keys.Where(key => !saved.ContainsKey(key)));
        foreach (var key in order)
        {
            var panel = new DockPanelViewModel(catalog[key], saved.GetValueOrDefault(key));
            panel.PropertyChanged += OnPanelChanged;
            Panels.Add(panel);
        }

        Menu = [];
        BuildMenu();
    }

    /// <summary>Все зарегистрированные панели в порядке колонки (скрытые и откреплённые — тоже, вид их не рисует).</summary>
    public ObservableCollection<DockPanelViewModel> Panels { get; } = [];

    /// <summary>Меню «+»: видимость · «Закреплено» · «позже».</summary>
    public ObservableCollection<MenuItemViewModel> Menu { get; }

    /// <summary>Панель, которую тянут сейчас; null — перетаскивания нет.</summary>
    public DockPanelViewModel? Dragging
    {
        get => _dragging;
        private set => Set(ref _dragging, value);
    }

    public DockPanelViewModel? Panel(string key) => Panels.FirstOrDefault(panel => panel.Key == key);

    /// <summary>Активная сессия сменилась — содержимое панелей пересобирается; null — сессии нет.</summary>
    public void Attach(SessionPanelsViewModel? panels)
    {
        foreach (var panel in Panels)
        {
            panel.Content = panels is null ? null : panel.Descriptor.Content?.Invoke(panels);
        }
    }

    /// <summary>Переставить панель перед <paramref name="beforeKey"/> (null — в конец); порядок сохраняется.</summary>
    public void Move(string key, string? beforeKey)
    {
        var panel = Panel(key);
        var before = beforeKey is null ? null : Panel(beforeKey);
        if (panel is null || ReferenceEquals(panel, before))
        {
            return;
        }

        var from = Panels.IndexOf(panel);
        var to = before is null ? Panels.Count : Panels.IndexOf(before); // «в конец» — за последней
        if (from == to || from + 1 == to)
        {
            return; // уже на месте
        }

        Panels.Move(from, from < to ? to - 1 : to);
        Persist();
    }

    public void Show(string key) => SetVisible(key, true);

    public void Hide(string key) => SetVisible(key, false);

    private void SetVisible(string key, bool visible)
    {
        if (Panel(key) is { IsVisible: var current } panel && current != visible)
        {
            panel.IsVisible = visible;
        }
    }

    /// <summary>Схватили панель за шапку — она рисуется полупрозрачной, пока указатель держат.</summary>
    public void StartDrag(string key)
    {
        EndDrag(false);
        if (Panel(key) is { } panel)
        {
            Dragging = panel;
            panel.IsDragging = true;
        }
    }

    /// <summary>Указатель над колонкой: панель <paramref name="beforeKey"/> подсвечена линией сверху (null — «в конец», линия под последней).</summary>
    public void SetDropTarget(string? beforeKey)
    {
        if (_hasDropTarget && _dropBeforeKey == beforeKey)
        {
            return;
        }

        _hasDropTarget = true;
        _dropBeforeKey = beforeKey;
        var last = Panels.LastOrDefault(panel => panel.IsShown && !ReferenceEquals(panel, Dragging));
        foreach (var panel in Panels)
        {
            panel.IsDropBefore = panel.Key == beforeKey;
            panel.IsDropAfter = beforeKey is null && ReferenceEquals(panel, last);
        }
    }

    /// <summary>Отпустили: с фиксацией — панель переезжает на место метки; без — просто снять подсветку.</summary>
    public void EndDrag(bool commit)
    {
        var dragged = Dragging;
        var before = _dropBeforeKey;
        if (dragged is { IsDragging: true } panel)
        {
            panel.IsDragging = false;
        }

        foreach (var p in Panels)
        {
            p.IsDropBefore = p.IsDropAfter = false;
        }

        Dragging = null;
        _hasDropTarget = false;
        _dropBeforeKey = null;
        if (commit && dragged is not null)
        {
            Move(dragged.Key, before == dragged.Key ? null : before);
        }
    }

    private void Persist() => _layout.SetPanels(Panels.Select(panel => new PanelLayout(panel.Key, panel.IsVisible, panel.IsPinned, panel.IsCollapsed)).ToArray());

    /// <summary>Панель меняется из вида (крестик, «±», меню) — галочки меню следуют, раскладка пишется.</summary>
    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not DockPanelViewModel panel || !_menuItems.TryGetValue(panel.Key, out var items))
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(DockPanelViewModel.IsVisible):
                items.Visible.IsChecked = panel.IsVisible;
                items.Pinned.IsEnabled = panel.IsVisible;
                break;
            case nameof(DockPanelViewModel.IsPinned):
                items.Pinned.IsChecked = panel.IsPinned;
                break;
            case nameof(DockPanelViewModel.IsCollapsed):
                break; // только в раскладку
            default:
                return; // перетаскивание, содержимое, подзаголовок — не раскладка
        }

        Persist();
    }

    private void BuildMenu()
    {
        var pinnedItems = new List<MenuItemViewModel>();
        foreach (var panel in Panels)
        {
            var visible = new MenuItemViewModel(panel.Title, MenuEntryKind.Toggle) { IsChecked = panel.IsVisible };
            var pinned = new MenuItemViewModel(panel.Title, MenuEntryKind.Toggle) { IsChecked = panel.IsPinned, IsEnabled = panel.IsVisible };
            visible.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MenuItemViewModel.IsChecked))
                {
                    panel.IsVisible = visible.IsChecked;
                }
            };
            pinned.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MenuItemViewModel.IsChecked))
                {
                    panel.IsPinned = pinned.IsChecked;
                }
            };
            _menuItems[panel.Key] = (visible, pinned);
            Menu.Add(visible);
            pinnedItems.Add(pinned);
        }

        Menu.Add(MenuItemViewModel.Separator());
        Menu.Add(MenuItemViewModel.Heading("Закреплено"));
        foreach (var pinned in pinnedItems)
        {
            Menu.Add(pinned);
        }

        Menu.Add(MenuItemViewModel.Separator());
        foreach (var later in PanelCatalog.Later)
        {
            Menu.Add(MenuItemViewModel.Later(later.Title));
        }
    }
}
