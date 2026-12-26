using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace Rharness.Desktop.Tests;

/// <summary>Помощники тестов настроек R0.8: кнопка с командой и параметром (строки реестра MCP/skills — один ParameterCommand на вкладку).</summary>
internal static partial class Ui
{
    public static Button Button<T>(this TopLevel window, ICommand command, T parameter) where T : class
    {
        window.UpdateLayout();
        return window.Find<Button>(button => button.Command == command && Equals(button.CommandParameter, parameter))
            ?? throw new InvalidOperationException("Кнопка с параметром не найдена");
    }

    /// <summary>Клик по кнопке, которая может быть за пределами прокрутки (блок хранения — внизу длинной вкладки): сначала BringIntoView.</summary>
    public static async Task ClickScrolledAsync(this TopLevel window, Control target)
    {
        window.UpdateLayout();
        target.BringIntoView();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
        while (DateTime.UtcNow < deadline)
        {
            await Flush();
            window.UpdateLayout();
            var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window);
            if (point is { } p && p.Y >= 0 && p.Y < window.Bounds.Height && p.X >= 0 && p.X < window.Bounds.Width)
            {
                break; // плавная прокрутка Fluent закончилась — кнопка в окне
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        window.Click(target);
    }
}
