using System.Collections.ObjectModel;
using Rharness.Client;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Вкладка «Харнесы» (features 2.1, 2.2): каталог с закреплённой версией + статус установки; «Установить» — долгий
/// запрос <c>harnesses/install</c>, прогресс — уведомлениями только своего харнеса (фильтрует клиент), ошибки
/// сети/checksum — текстом в строке. Установка меняет «готово» → <see cref="SettingsTabViewModel.Changed"/>.
/// </summary>
public sealed class HarnessesTabViewModel : SettingsTabViewModel
{
    private readonly SupervisorClient _client;
    private readonly IUiDispatcher _dispatcher;

    public HarnessesTabViewModel(SupervisorClient client, IUiDispatcher dispatcher) : base("Харнесы")
    {
        _client = client;
        _dispatcher = dispatcher;
    }

    public ObservableCollection<HarnessItemViewModel> Harnesses { get; } = [];

    public override async Task RefreshAsync()
    {
        Busy(true);
        Error = null;
        try
        {
            var catalog = await _client.Harnesses.CatalogAsync().ConfigureAwait(false);
            var status = await _client.Harnesses.StatusAsync().ConfigureAwait(false);
            _dispatcher.Post(() => Apply(catalog.Harnesses, status.Harnesses));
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

    private void Apply(CatalogEntry[] catalog, HarnessStatus[] statuses)
    {
        foreach (var entry in catalog)
        {
            var item = Harnesses.FirstOrDefault(candidate => candidate.Name == entry.Name);
            if (item is null)
            {
                item = new HarnessItemViewModel(entry, this);
                Harnesses.Add(item);
            }

            var status = statuses.FirstOrDefault(candidate => candidate.Name == entry.Name);
            if (status is not null && !item.IsInstalling)
            {
                item.Apply(status);
            }
        }
    }

    /// <summary>«Установить» по имени (из другой вкладки); такого харнеса в каталоге нет — ничего.</summary>
    public Task InstallAsync(string name)
    {
        var item = Harnesses.FirstOrDefault(candidate => candidate.Name == name);
        return item is null ? Task.CompletedTask : InstallAsync(item);
    }

    /// <summary>Установка с прогрессом: отчёты приходят в потоке чтения канала — перебрасываем в UI по одному, порядок сохранён.</summary>
    public async Task InstallAsync(HarnessItemViewModel item)
    {
        if (!item.CanInstall)
        {
            return;
        }

        item.BeginInstall();
        RaiseChanged();
        var progress = new InlineProgress<InstallProgressNotification>(notification => _dispatcher.Post(() => item.Report(notification)));
        try
        {
            var status = await _client.Harnesses.InstallAsync(item.Name, progress).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                item.Complete(status);
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() =>
            {
                item.Fail(e);
                RaiseChanged();
            });
        }
    }
}
