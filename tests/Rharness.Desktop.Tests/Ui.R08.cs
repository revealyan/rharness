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
}
