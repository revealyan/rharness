using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;

namespace Rharness.Desktop.Tests;

/// <summary>Помощники тестов главной: текст ассистента в Inlines, флайауты (отдельный TopLevel) и снимки кадров.</summary>
internal static partial class Ui
{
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
            Rharness.Desktop.Views.Home.Dock.DockMenuFlyout dockMenu => dockMenu.Presenter,
            Rharness.Desktop.Views.Home.ContextFlyout popover => popover.Presenter,
            Rharness.Desktop.Views.Home.OverflowFlyout overflow => overflow.Presenter, // «⋯» в композере
            _ => null,
        };
        if (presenter is null)
        {
            throw new InvalidOperationException($"Флайаут кнопки не открыт (Flyout={button.Flyout?.GetType().Name ?? "null"}, IsOpen={button.Flyout?.IsOpen}, bounds={button.Bounds})");
        }

        TopLevel.GetTopLevel(presenter)!.UpdateLayout();
        return presenter;
    }

    /// <summary>Кадр окна в PNG — только когда задан RHARNESS_SNAPSHOT_DIR (разбор глазами, не проверка).</summary>
    public static void Snapshot(this TopLevel window, string name) => Snapshot(window, name, null);

    /// <summary>
    /// То же с попапом: PopupRoot (флайауты) — отдельный TopLevel, в кадр окна не попадает; снимаем и его (файл -popup).
    /// Часы перед кадром гоним на ~2 с: анимации появления (180 мс) заканчиваются, курсор — в видимой фазе.
    /// </summary>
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
