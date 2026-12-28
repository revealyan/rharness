using Rharness.Presentation.Notifications;
using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// «Импорт» внизу сайдбара (features 2.5, R0.4): открывает диалог <see cref="Import"/> (<c>foreign/list</c>, поиск,
/// «Импортировать»); после импорта — обновить список сессий и открыть импортированную. Старый супервизор без
/// <c>project/*</c>/<c>foreign/*</c> — ошибка текстом в диалоге.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>Диалог «Импорт чужих сессий»: открыт/закрыт, строки, поиск, импорт.</summary>
    public ImportDialogViewModel Import { get; private set; } = null!;

    /// <summary>Кнопка «Импорт» внизу сайдбара: открыть диалог и прочитать список.</summary>
    public RharnessCommand OpenImportCommand { get; private set; } = null!;

    private void InitImport()
    {
        Import = new ImportDialogViewModel(_client, _dispatcher, _installedHarnesses.FirstOrDefault() ?? "claude");
        Import.Imported += OnForeignImported;
        OpenImportCommand = new RharnessCommand(() => Import.OpenAsync(), dispatcher: _dispatcher);
    }

    /// <summary><c>foreign/import</c> удался: список у супервизора пополнился — перечитать и открыть новую строку; файл был больше
    /// лимита импорта (<see cref="ForeignImportResult.Truncated"/> — только последние 2 000 записей) — подсказка тостом.</summary>
    private void OnForeignImported(ForeignImportResult result)
    {
        if (result.Truncated)
        {
            Notification?.Invoke(ToastTexts.ImportTruncated);
        }

        _ = RefreshAndOpenAsync(result.SessionId);
    }

    private async Task RefreshAndOpenAsync(string sessionId)
    {
        await RefreshAsync().ConfigureAwait(false);
        _dispatcher.Post(() =>
        {
            if (_items.TryGetValue(sessionId, out var item))
            {
                Open(item);
            }
        });
    }
}
