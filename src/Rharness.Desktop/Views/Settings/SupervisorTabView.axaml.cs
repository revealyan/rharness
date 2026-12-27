using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Rharness.Presentation.Settings;

namespace Rharness.Desktop.Views.Settings;

/// <summary>
/// «Открыть каталог данных» / «Открыть лог»: путь — из view-model (событие <see cref="SupervisorTabViewModel.OpenFolderRequested"/>),
/// запуск — проводником системы (<c>Process.Start</c> с <c>UseShellExecute</c>): это единственное, что делает окно в этой вкладке.
/// Подписка — на текущий DataContext (вкладка пересоздаётся при переподключении).
/// </summary>
public partial class SupervisorTabView : UserControl
{
    private SupervisorTabViewModel? _subscribed;

    public SupervisorTabView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Resubscribe();
    }

    private void Resubscribe()
    {
        if (_subscribed is not null)
        {
            _subscribed.OpenFolderRequested -= OpenFolder;
        }

        _subscribed = DataContext as SupervisorTabViewModel;
        if (_subscribed is not null)
        {
            _subscribed.OpenFolderRequested += OpenFolder;
        }
    }

    private static void OpenFolder(string path)
    {
        var target = File.Exists(path) ? Path.GetDirectoryName(path) : path;
        if (target is null || !Directory.Exists(target))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Trace.TraceError("rharness: открыть каталог не удалось: " + e.Message);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Resubscribe(); // вернулись в дерево с прежним DataContext — подписка снова
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_subscribed is not null)
        {
            _subscribed.OpenFolderRequested -= OpenFolder;
            _subscribed = null;
        }
    }
}
