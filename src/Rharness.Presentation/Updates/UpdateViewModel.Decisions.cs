namespace Rharness.Presentation.Updates;

/// <summary>
/// Решения человека и их хранение (<see cref="ClientSettings"/>): «Напомнить позже» (сутки), «Пропустить эту версию»
/// (до следующей версии), «Проверять обновления автоматически», тост «Обновлено до X» после рестарта.
/// </summary>
public sealed partial class UpdateViewModel
{
    /// <summary>«Напомнить позже» = через сутки.</summary>
    public static readonly TimeSpan RemindLaterInterval = TimeSpan.FromDays(1);

    /// <summary>Чекбокс «Проверять обновления автоматически» (вкладка «О программе»); сразу пишется в настройки.</summary>
    public bool AutoCheckEnabled
    {
        get => Settings.AutoCheckUpdates;
        set
        {
            if (Settings.AutoCheckUpdates == value)
            {
                return;
            }

            Settings.AutoCheckUpdates = value;
            _settings.Save();
            OnPropertyChanged();
        }
    }

    /// <summary>Версия, которую пропустили (для текста вкладки); null — ничего не пропущено.</summary>
    public string? SkippedVersion => Settings.SkippedVersion;

    /// <summary>Карточка уходит на сутки; пакет остаётся скачанным, по истечении карточка вернётся без проверки сети.</summary>
    private void RemindLater()
    {
        Settings.RemindAfterUtc = _utcNow().Add(RemindLaterInterval);
        _settings.Save();
        DismissToast();
        IsPostponed = true;
    }

    private void EndRemindLater()
    {
        Settings.RemindAfterUtc = null;
        _settings.Save();
        IsPostponed = false;
    }

    /// <summary>Эта версия больше не предлагается — пока не выйдет другая (она пройдёт сравнение и появится).</summary>
    private void SkipVersion()
    {
        if (Update is not { } update)
        {
            return;
        }

        Settings.SkippedVersion = update.Version;
        Settings.RemindAfterUtc = null;
        _settings.Save();
        DismissToast();
        IsPostponed = false;
        ConfirmBeforeRestart = false;
        State = UpdateState.UpToDate; // Update остаётся — вкладка «О программе» поясняет, что версия пропущена
    }

    /// <summary>Скачано — тост «Пришла обнова X — Обновить?» (кнопка = «Обновить»); карточка в сайдбаре и так видна.</summary>
    private void Announce(AvailableUpdate update) => ShowToast($"Пришла обнова {update.Version}", "Обновить", UpdateCommand);

    /// <summary>
    /// После рестарта ради обновления (<see cref="ClientSettings.UpdatedToVersion"/> записан перед выходом): совпало с
    /// текущей версией — один раз тост «Обновлено до X»; не совпало (обновление не применилось) — флаг просто стираем.
    /// </summary>
    private void ShowUpdatedToastOnce()
    {
        if (Settings.UpdatedToVersion is not { } updatedTo)
        {
            return;
        }

        Settings.UpdatedToVersion = null;
        _settings.Save();
        if (updatedTo == CurrentVersion)
        {
            ShowToast($"Обновлено до {updatedTo}");
        }
    }
}
