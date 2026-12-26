using System.Windows.Input;

namespace Rharness.Presentation;

/// <summary>Какой пункт меню: действие, переключатель (галочка), заголовок раздела, разделитель, недоступная заглушка.</summary>
public enum MenuEntryKind
{
    /// <summary>Кнопка: <see cref="MenuItemViewModel.Command"/>; недоступна, пока команда не может выполниться.</summary>
    Action,

    /// <summary>Галочка: <see cref="MenuItemViewModel.IsChecked"/> ⇄ состояние (двусторонне).</summary>
    Toggle,

    /// <summary>Тусклый заголовок раздела («Закреплено»), некликабельный.</summary>
    Heading,

    /// <summary>Линия между разделами.</summary>
    Separator,

    /// <summary>Заглушка «позже»: тусклая, некликабельная, с подписью <see cref="MenuItemViewModel.Hint"/>.</summary>
    Later,
}

/// <summary>
/// Пункт меню «⋯» и «+» (R0.6b): один view-model на все меню оболочки — Desktop собирает из списка настоящие
/// <c>MenuItem</c>/<c>Separator</c> (<c>DockMenuFlyout</c>). Переключатель синхронизирует с владельцем тот, кто его создал.
/// </summary>
public sealed class MenuItemViewModel : ViewModelBase
{
    public MenuItemViewModel(string title, MenuEntryKind kind, ICommand? command = null, string? hint = null)
    {
        Title = title;
        Kind = kind;
        Command = command;
        Hint = hint;
    }

    /// <summary>Разделитель.</summary>
    public static MenuItemViewModel Separator() => new(string.Empty, MenuEntryKind.Separator);

    /// <summary>Тусклый заголовок раздела.</summary>
    public static MenuItemViewModel Heading(string title) => new(title, MenuEntryKind.Heading);

    /// <summary>Заглушка «позже».</summary>
    public static MenuItemViewModel Later(string title, string hint = "позже") => new(title, MenuEntryKind.Later, hint: hint);

    public string Title { get; }

    public MenuEntryKind Kind { get; }

    /// <summary>Команда пункта <see cref="MenuEntryKind.Action"/>; null — у прочих видов.</summary>
    public ICommand? Command { get; }

    /// <summary>Подпись тусклым рядом с заголовком («позже», подсказка аргумента команды).</summary>
    public string? Hint { get; }

    /// <summary>Кликабельный: действие или переключатель (заголовок, разделитель и «позже» — нет).</summary>
    public bool IsClickable => Kind is MenuEntryKind.Action or MenuEntryKind.Toggle;

    /// <summary>Галочка переключателя; ставится из меню и из владельца.</summary>
    public bool IsChecked
    {
        get => _isChecked;
        set => Set(ref _isChecked, value);
    }

    private bool _isChecked;

    /// <summary>Переключатель выключен владельцем (например, «закреплено» у скрытой панели).</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set => Set(ref _isEnabled, value);
    }

    private bool _isEnabled = true;
}
