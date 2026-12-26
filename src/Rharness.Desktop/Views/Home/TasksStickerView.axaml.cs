using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Rharness.Desktop.Controls;
using Rharness.Protocol;
using TaskStatus = Rharness.Protocol.TaskStatus;

namespace Rharness.Desktop.Views.Home;

public partial class TasksStickerView : UserControl
{
    public TasksStickerView() => InitializeComponent();
}

/// <summary>Статус задачи → точка стикера: идущая — акцентная (◌), ждущая — нейтральная (○); выполненные в списке не рисуются.</summary>
public sealed class TaskStatusToDot : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is TaskStatus status
        ? status == TaskStatus.InProgress ? StatusDotState.Accent : StatusDotState.Neutral
        : StatusDotState.Neutral;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
