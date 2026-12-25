using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Rharness.Desktop.Controls;

/// <summary>Состояние точки статуса (сайдбар «работает / ждёт / упала», строки аккаунтов и харнесов).</summary>
public enum StatusDotState
{
    /// <summary>Нейтральная — серая (не проверен, не запущено).</summary>
    Neutral,

    /// <summary>Зелёная — рабочий, установлен, найден.</summary>
    Ok,

    /// <summary>Оранжевая — устарел, не установлен, ждёт внимания.</summary>
    Warning,

    /// <summary>Красная — ошибка, протух, умер.</summary>
    Error,

    /// <summary>Акцентная — активная сессия, в работе.</summary>
    Accent,

    /// <summary>Акцентная — занято (идёт установка, проверка); анимация — отдельный шаг.</summary>
    Busy,
}

/// <summary>
/// Точка статуса 8×8, цвет — по <see cref="State"/> (псевдоклассы <c>:neutral</c> <c>:ok</c> <c>:warning</c>
/// <c>:error</c> <c>:accent</c> <c>:busy</c>, кисти — в теме). Ставится рядом с текстом состояния.
/// </summary>
public class StatusDot : TemplatedControl
{
    public static readonly StyledProperty<StatusDotState> StateProperty =
        AvaloniaProperty.Register<StatusDot, StatusDotState>(nameof(State));

    public StatusDotState State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public StatusDot()
    {
        Width = 8;
        Height = 8;
        Focusable = false;
        UpdateState(State);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty)
        {
            UpdateState(change.GetNewValue<StatusDotState>());
        }
    }

    private void UpdateState(StatusDotState state)
    {
        PseudoClasses.Set(":neutral", state == StatusDotState.Neutral);
        PseudoClasses.Set(":ok", state == StatusDotState.Ok);
        PseudoClasses.Set(":warning", state == StatusDotState.Warning);
        PseudoClasses.Set(":error", state == StatusDotState.Error);
        PseudoClasses.Set(":accent", state == StatusDotState.Accent);
        PseudoClasses.Set(":busy", state == StatusDotState.Busy);
    }
}
