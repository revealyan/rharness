namespace Rharness.Presentation.Updates;

/// <summary>
/// Настройки клиента (features 5.5, раздел 5 «Общие»), которые живут вне супервизора: обновления. Desktop хранит их
/// файлом <c>client-settings.json</c> в каталоге данных (<c>%LOCALAPPDATA%\rharness-data</c>), тесты — в памяти.
/// Простая запись с публичными свойствами — Desktop сериализует source-gen JSON.
/// </summary>
public sealed class ClientSettings
{
    /// <summary>«Проверять обновления автоматически» — фоновая проверка при старте и каждые 4 часа (вкл по умолчанию).</summary>
    public bool AutoCheckUpdates { get; set; } = true;

    /// <summary>Версия, которую человек пропустил («Пропустить эту версию»); не показывается, пока не выйдет другая.</summary>
    public string? SkippedVersion { get; set; }

    /// <summary>«Напомнить позже»: до этого времени (UTC) скачанное обновление не предлагаем; null — не откладывали.</summary>
    public DateTime? RemindAfterUtc { get; set; }

    /// <summary>
    /// Флаг «перезапускаемся ради обновления до этой версии»: пишется перед <see cref="IUpdater.ApplyAndRestart"/>,
    /// после старта новая версия один раз показывает тост «Обновлено до X» и стирает флаг.
    /// </summary>
    public string? UpdatedToVersion { get; set; }
}

/// <summary>Хранилище настроек клиента: настройки загружены при создании, <see cref="Save"/> записывает их как есть.</summary>
public interface IClientSettingsStore
{
    ClientSettings Settings { get; }

    void Save();
}

/// <summary>Настройки в памяти (тесты): считает сохранения.</summary>
public sealed class MemoryClientSettingsStore : IClientSettingsStore
{
    public MemoryClientSettingsStore(ClientSettings? settings = null) => Settings = settings ?? new ClientSettings();

    public ClientSettings Settings { get; set; }

    public int Saves { get; private set; }

    public void Save() => Saves++;
}
