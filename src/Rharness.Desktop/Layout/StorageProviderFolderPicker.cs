using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Layout;

/// <summary>
/// «+ Проект» (R0.3): системный диалог выбора папки через <c>IStorageProvider</c> главного окна; null — человек отменил
/// или окна нет (headless). Папку возвращаем как путь — супервизор проверит, что она существует (<c>PROJECT_NOT_FOUND</c>).
/// </summary>
public sealed class StorageProviderFolderPicker : IFolderPicker
{
    public async Task<string?> PickFolderAsync()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } window } || window.StorageProvider is null)
        {
            return null;
        }

        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Папка проекта",
            AllowMultiple = false,
        });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }
}
