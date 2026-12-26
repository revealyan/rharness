using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Rharness.Desktop.Views.Home;
using Rharness.Presentation.Shell;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Помощники тестов сайдбара (R0.3): строка по id, правая кнопка → контекстное меню, шеврон родителя, params запроса.</summary>
internal static partial class Ui
{
    /// <summary>Кнопка-строка сайдбара по id сессии (DataContext строки — SessionListItemViewModel); нет — null.</summary>
    public static Button? RowOrNull(this TopLevel window, string sessionId)
    {
        window.UpdateLayout();
        return window.Find<Button>(button => button.Classes.Contains("row") && button.DataContext is SessionListItemViewModel row && row.SessionId == sessionId);
    }

    /// <summary>То же с проверкой: строка обязана быть в дереве.</summary>
    public static Button Row(this TopLevel window, string sessionId) =>
        RowOrNull(window, sessionId) ?? throw new InvalidOperationException("Строка сайдбара не найдена: " + sessionId);

    /// <summary>Нажатие клавиши (Return, Escape, Ctrl+F): событие идёт в элемент с фокусом и всплывает до KeyBindings HomeView.</summary>
    public static void Press(this TopLevel window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var (physical, symbol) = key switch
        {
            Key.Return => (PhysicalKey.Enter, "\r"),
            Key.Escape => (PhysicalKey.Escape, "\u001b"),
            Key.F => (PhysicalKey.F, "f"),
            _ => throw new ArgumentOutOfRangeException(nameof(key)),
        };
        window.KeyPress(key, modifiers, physical, symbol);
    }

    /// <summary>Шеврон сворачивания у родителя с дочерними (кнопка с ToggleChildrenCommand внутри строки); нет — null.</summary>
    public static Button? Chevron(this Button row) => row.Find<Button>(button => button.Command is not null && button.Classes.Contains("icon"));

    /// <summary>
    /// Правая кнопка по контролу → содержимое его ContextFlyout (CardsMenuFlyout держит presenter; PopupRoot — отдельный TopLevel).
    /// Кликать пункты — в окне попапа: <c>TopLevel.GetTopLevel(menu)</c>.
    /// </summary>
    public static Control OpenContextMenu(this TopLevel window, Control target)
    {
        window.UpdateLayout();
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("Контрол вне окна");
        window.MouseMove(point, RawInputModifiers.None);
        window.MouseDown(point, MouseButton.Right, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Right, RawInputModifiers.None);
        var flyout = target.ContextFlyout as CardsMenuFlyout;
        var presenter = flyout?.Presenter;
        if (flyout is not { IsOpen: true } || presenter is null)
        {
            throw new InvalidOperationException($"Контекстное меню не открылось (IsOpen={flyout?.IsOpen})");
        }

        TopLevel.GetTopLevel(presenter)!.UpdateLayout();
        return presenter;
    }

    /// <summary>Видимый пункт меню с этим заголовком; нет — null.</summary>
    public static MenuItem? ItemOrNull(this Control menu, string header) =>
        menu.Find<MenuItem>(item => item.Header as string == header && item.IsEffectivelyVisible);

    /// <summary>То же с проверкой.</summary>
    public static MenuItem Item(this Control menu, string header) =>
        ItemOrNull(menu, header) ?? throw new InvalidOperationException("Пункт меню не найден: " + header);

    /// <summary>Последний запрос с этим методом, который фиктивный супервизор получил от оболочки.</summary>
    public static RpcMessage Request(this FakeSupervisor supervisor, string method) =>
        supervisor.Requests.LastOrDefault(request => request.Method == method)
            ?? throw new InvalidOperationException("Запрос не приходил: " + method);

    /// <summary>params запроса в типе протокола (source-gen).</summary>
    public static T Params<T>(this RpcMessage request, JsonTypeInfo<T> typeInfo) =>
        JsonSerializer.Deserialize(request.Params ?? RpcMessage.EmptyObject, typeInfo)!;
}
