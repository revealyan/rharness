namespace Rharness.Presentation.Shell;

/// <summary>
/// Раскладка одной панели dock (R0.6b): ключ дескриптора, видимость, «закреплено» (панель в колонке; откреплённая —
/// вкладка внизу колонки, открывается поверх) и свёрнутость («±»). Порядок панелей — порядок в массиве.
/// </summary>
public sealed record PanelLayout(string Key, bool Visible = true, bool Pinned = true, bool Collapsed = false);

/// <summary>
/// Раскладка оболочки — клиентские настройки (features 5.2 «профиль оболочки»): свёрнут ли сайдбар до рейки (R0.3),
/// порядок и состояние панелей dock (R0.6b). Живёт на машине клиента, не у супервизора.
/// </summary>
/// <param name="SidebarCollapsed">Сайдбар свёрнут до рейки 56 px (кнопка «☰» в рамке).</param>
/// <param name="Panels">Панели dock в порядке колонки; null — файл старой оболочки, панели по умолчанию.</param>
public sealed record ShellLayout(bool SidebarCollapsed = false, PanelLayout[]? Panels = null);

/// <summary>
/// Где хранится раскладка: Desktop — файл в каталоге данных (<c>rharness-data\shell-layout.json</c>), тесты — в памяти
/// (<see cref="MemoryShellLayoutStore"/>). Best effort: прочитать не вышло — раскладка по умолчанию.
/// </summary>
public interface IShellLayoutStore
{
    ShellLayout? Load();

    void Save(ShellLayout layout);
}

public sealed class MemoryShellLayoutStore : IShellLayoutStore
{
    public ShellLayout? Current { get; private set; }

    public ShellLayout? Load() => Current;

    public void Save(ShellLayout layout) => Current = layout;
}

/// <summary>Раскладка как view-model: меняется — сохраняется через магазин.</summary>
public sealed class ShellLayoutSettings : ViewModelBase
{
    private readonly IShellLayoutStore _store;
    private ShellLayout _layout;

    public ShellLayoutSettings(IShellLayoutStore? store = null)
    {
        _store = store ?? new MemoryShellLayoutStore();
        _layout = _store.Load() ?? new ShellLayout();
    }

    public bool IsSidebarCollapsed
    {
        get => _layout.SidebarCollapsed;
        set
        {
            if (value == _layout.SidebarCollapsed)
            {
                return;
            }

            _layout = _layout with { SidebarCollapsed = value };
            _store.Save(_layout);
            OnPropertyChanged();
        }
    }

    /// <summary>Сохранённое состояние панелей dock (R0.6b) в сохранённом порядке; пусто — ещё не сохраняли.</summary>
    public IReadOnlyList<PanelLayout> Panels => _layout.Panels ?? [];

    /// <summary>Новая раскладка панелей — записывается целиком (порядок массива и есть порядок колонки).</summary>
    public void SetPanels(IReadOnlyList<PanelLayout> panels)
    {
        _layout = _layout with { Panels = panels.ToArray() };
        _store.Save(_layout);
        OnPropertyChanged(nameof(Panels));
    }
}

/// <summary>
/// Выбор папки для «+ Проект»: Desktop — системный диалог (<c>IStorageProvider</c>), тесты — заглушка, которая
/// ничего не выбирает. Возвращает путь или null (человек отменил).
/// </summary>
public interface IFolderPicker
{
    Task<string?> PickFolderAsync();
}

public sealed class NullFolderPicker : IFolderPicker
{
    public static readonly NullFolderPicker None = new();

    public Task<string?> PickFolderAsync() => Task.FromResult<string?>(null);
}
