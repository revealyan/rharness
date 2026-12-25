using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Rharness.Desktop.Views.Home;

/// <summary>
/// Флайауты, которые держат свой presenter: PopupRoot флайаута — отдельный TopLevel, из окна содержимое не найти,
/// а headless-тестам нужно кликать пункты меню и снимать кадр попапа. Поведение — как у базовых.
/// </summary>
public sealed class CardsMenuFlyout : MenuFlyout
{
    public MenuFlyoutPresenter? Presenter { get; private set; }

    protected override Control CreatePresenter() => Presenter = (MenuFlyoutPresenter)base.CreatePresenter();
}

/// <summary>Поповер контекста в композере (кадр H) — обычный Flyout с доступом к presenter.</summary>
public sealed class ContextFlyout : Flyout
{
    public FlyoutPresenter? Presenter { get; private set; }

    protected override Control CreatePresenter() => Presenter = (FlyoutPresenter)base.CreatePresenter();
}

/// <summary>«⋯» в композере — чипы, не влезшие в ряд; Flyout с доступом к presenter (тесты ищут чипы в попапе).</summary>
public sealed class OverflowFlyout : Flyout
{
    public FlyoutPresenter? Presenter { get; private set; }

    protected override Control CreatePresenter() => Presenter = (FlyoutPresenter)base.CreatePresenter();
}
