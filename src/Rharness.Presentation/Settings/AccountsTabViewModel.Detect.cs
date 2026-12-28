using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>Наполнение вкладки: при открытии — кэш супервизора (<c>accounts/list</c>); «Обнаружить» — <c>accounts/detect</c> по каждому харнесу каталога (feature 1.2).</summary>
public sealed partial class AccountsTabViewModel
{
    /// <summary>При открытии — что супервизор знает сейчас (<c>accounts/list</c>, кэш); «Обнаружить» — отдельная кнопка.</summary>
    public override async Task RefreshAsync()
    {
        Begin();
        try
        {
            var status = await _client.Harnesses.StatusAsync().ConfigureAwait(false);
            var listed = await _client.Accounts.ListAsync().ConfigureAwait(false);
            var installed = Installed(status);
            var catalog = await _client.Harnesses.CatalogAsync().ConfigureAwait(false);
            await LoadDefaultsAsync(catalog.Harnesses).ConfigureAwait(false);
            _dispatcher.Post(() => Apply(listed.Accounts, installed, catalog.Harnesses));
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
        finally
        {
            _dispatcher.Post(() => Busy(false));
        }
    }

    /// <summary>Обнаружить на этом компьютере (feature 1.2): родные конфиги и env — сейчас.</summary>
    public async Task DetectAsync()
    {
        Begin();
        try
        {
            var catalog = await _client.Harnesses.CatalogAsync().ConfigureAwait(false);
            var status = await _client.Harnesses.StatusAsync().ConfigureAwait(false);
            var installed = Installed(status);
            var found = new List<AccountInfo>();
            foreach (var entry in catalog.Harnesses)
            {
                try
                {
                    found.AddRange((await _client.Accounts.DetectAsync(entry.Name).ConfigureAwait(false)).Accounts);
                }
                catch (RpcException e) when (e.Is(RpcErrorCode.NotSupported))
                {
                    // у харнеса нет родных аккаунтов (Codex — только по ключу, accounts:codex позже): искать нечего, не ошибка
                }
            }

            await LoadDefaultsAsync(catalog.Harnesses).ConfigureAwait(false);
            _dispatcher.Post(() => Apply(found, installed, catalog.Harnesses));
            _dispatcher.Post(() => StatusText = found.Count == 0
                ? "Аккаунты не найдены — не залогинен → Войти"
                : "Найдено: " + Formatting.Count(found.Count, "аккаунт", "аккаунта", "аккаунтов"));
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
        finally
        {
            _dispatcher.Post(() => Busy(false));
        }
    }

    private static HashSet<string> Installed(HarnessesStatusResult status) =>
        status.Harnesses.Where(harness => harness.State is HarnessState.Installed or HarnessState.InstalledOutdated)
            .Select(harness => harness.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
