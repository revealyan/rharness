using Rharness.Presentation.Updates;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Вкладка «О программе» (задача 15, features 11.2): версия, как установлена копия, блок обновлений — тот же
/// <see cref="UpdateViewModel"/>, что и в карточке сайдбара (проверить, скачать, перезапустить). Ничего не загружает.
/// </summary>
public sealed class AboutTabViewModel : SettingsTabViewModel
{
    public AboutTabViewModel(UpdateViewModel? update, IUiDispatcher dispatcher) : base("О программе", dispatcher)
    {
        Update = update;
    }

    public UpdateViewModel? Update { get; }

    public string VersionText => Update?.CurrentVersion ?? "неизвестна";

    public bool HasUpdater => Update is not null;

    /// <summary>«Установщик (Velopack) — обновления из GitHub Releases» или «без установщика — обновлять вручную».</summary>
    public string InstallText => Update is null
        ? string.Empty
        : Update.IsInstalled
            ? "установщик (Velopack) · обновления из GitHub Releases дельтами"
            : "без установщика (zip) — обновляться вручную, скачав новый архив";

    public override Task RefreshAsync() => Task.CompletedTask;
}
