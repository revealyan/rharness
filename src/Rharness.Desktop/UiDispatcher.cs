using Avalonia.Threading;
using Rharness.Presentation;

namespace Rharness.Desktop;

/// <summary>
/// <see cref="IUiDispatcher"/> оболочки: всё, что view-model меняет после await или из потока чтения канала,
/// ставится в очередь потока UI Avalonia — свойства и коллекции, к которым привязано окно, меняются только там.
/// </summary>
public sealed class UiDispatcher : IUiDispatcher
{
    public void Post(Action action) => Dispatcher.UIThread.Post(action);
}
