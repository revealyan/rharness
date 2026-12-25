
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Rharness.Client;
using Rharness.Presentation;
using Rharness.Protocol;

namespace Rharness.Desktop.Tests;

/// <summary>Фабрика клиента на фиктивном супервизоре: <see cref="SupervisorClient"/> поверх <see cref="InMemoryTransport"/>, с handshake.</summary>
internal sealed class FakeSupervisorFactory(FakeSupervisor supervisor) : ISupervisorFactory
{
    public async Task<SupervisorClient> CreateAsync(CancellationToken ct = default)
    {
        var client = new SupervisorClient(supervisor.Transport);
        await client.ConnectAsync(ct);
        return client;
    }
}

/// <summary>Поиск по визуальному дереву, клик мышью, барьер и снимок окна.</summary>
internal static class Ui
{
    /// <summary>Первый потомок типа (в глубину, включая части шаблонов).</summary>
    public static T? Find<T>(this Visual root, Func<T, bool>? predicate = null) where T : Control
    {
        foreach (var child in root.GetVisualChildren())
        {
            if (child is T match && (predicate is null || predicate(match)))
            {
                return match;
            }

            if (Find(child, predicate) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>Видимый TextBlock с таким текстом — строка экрана по view-model.</summary>
    public static TextBlock? VisibleText(this Visual root, string text) =>
        root.Find<TextBlock>(block => block.Text == text && block.IsEffectivelyVisible);

    /// <summary>Видимый TextBlock, чей Run (текст ассистента — Inlines с курсором) несёт этот текст.</summary>
    public static TextBlock? VisibleRunText(this Visual root, string text) =>
        root.Find<TextBlock>(block => block.IsEffectivelyVisible
            && block.Inlines is { } inlines && inlines.OfType<Run>().Any(run => run.Text == text));

    /// <summary>
    /// Кликает кнопку и отдаёт содержимое её флайаута. PopupRoot флайаута — отдельный TopLevel, в дереве окна его нет,
    /// поэтому флайауты главной (CardsMenuFlyout, ContextFlyout) держат свой presenter. Окно попапа для кликов и кадра —
    /// TopLevel.GetTopLevel(presenter).
    /// </summary>
    public static Control OpenFlyout(this TopLevel window, Button button)
    {
        window.Click(button);
        Control? presenter = button.Flyout switch
        {
            Rharness.Desktop.Views.Home.CardsMenuFlyout menu => menu.Presenter,
            Rharness.Desktop.Views.Home.ContextFlyout popover => popover.Presenter,
            _ => null,
        };
        if (presenter is null)
        {
            throw new InvalidOperationException("Флайаут кнопки не открыт");
        }

        TopLevel.GetTopLevel(presenter)!.UpdateLayout();
        return presenter;
    }

    public static IReadOnlyList<T> All<T>(this Visual root, Func<T, bool>? predicate = null) where T : Control
    {
        var found = new List<T>();
        void Visit(Visual visual)
        {
            if (visual is T match && (predicate is null || predicate(match)))
            {
                found.Add(match);
            }

            foreach (var child in visual.GetVisualChildren())
            {
                Visit(child);
            }
        }

        Visit(root);
        return found;
    }

    /// <summary>Кнопка с этой командой. Перед поиском — раскладка: содержимое UserControl-ов появляется в дереве только в measure-проходе.</summary>
    public static Button Button(this TopLevel window, ICommand command)
    {
        window.UpdateLayout();
        return window.Find<Button>(button => button.Command == command) ?? throw new InvalidOperationException("Кнопка не найдена");
    }

    /// <summary>Выполнить всё, что стоит в очереди UI-потока (состояния, поставленные через IUiDispatcher.Post).</summary>
    public static async Task Flush() => await Dispatcher.UIThread.InvokeAsync(() => { });

    /// <summary>Настоящий клик мышью по центру контрола (нажатие + отпускание) — как в реальном окне.</summary>
    public static void Click(this TopLevel window, Control target)
    {
        window.UpdateLayout();
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException("Контрол вне окна");
        window.MouseMove(point, RawInputModifiers.None);
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
    }

    /// <summary>
    /// Барьер: ответ на ping приходит после того, как разобрано всё отправленное раньше; затем выполняются все Post
    /// в UI-поток; затем ждём последний пересчёт «готово» и его Apply.
    /// </summary>
    public static async Task SettleAsync(AppViewModel app)
    {
        var client = app.Client ?? throw new InvalidOperationException("Не подключены");
        await client.Connection.RequestAsync("ping", RpcMessage.EmptyObject, TestContext.Current.CancellationToken);
        await Flush();
        await app.ReadinessRefresh;
        await Flush();
    }

    /// <summary>Ждёт условие опросом (до Timeout): продолжения после ответа супервизора идут через пул потоков и могут опоздать к барьеру.</summary>
    public static async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Условие не выполнено за 10 с");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await Flush();
    }

    /// <summary>Кадр окна в PNG — только когда задан RHARNESS_SNAPSHOT_DIR (разбор глазами, не проверка). Часы гоним на ~2 с: анимации появления (180 мс) заканчиваются, курсор — в видимой фазе.</summary>
    public static void Snapshot(this TopLevel window, string name)
    {
        Snapshot(window, name, null);
    }

    /// <summary>То же с подсказкой на кадре: PopupRoot (флайауты) — отдельный TopLevel, в кадр окна не попадает; снимаем и его.</summary>
    public static void Snapshot(this TopLevel window, string name, TopLevel? popup)
    {
        var dir = Environment.GetEnvironmentVariable("RHARNESS_SNAPSHOT_DIR");
        if (string.IsNullOrEmpty(dir))
        {
            return;
        }

        Directory.CreateDirectory(dir);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(120);
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(dir, name + ".png"));
        if (popup is { })
        {
            using var menu = popup.CaptureRenderedFrame();
            menu?.Save(Path.Combine(dir, name + "-popup.png"));
        }
    }
}
