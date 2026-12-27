using System.Text.Json.Serialization;
using Rharness.Protocol;

namespace Rharness.Presentation.Updates;

/// <summary>
/// Настройки клиента (features 5.5, раздел 5 «Общие»), которые живут вне супервизора: обновления, режим супервизора. Desktop
/// хранит их файлом <c>client-settings.json</c> в каталоге данных (<c>%LOCALAPPDATA%\rharness-data</c>), тесты — в памяти.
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

    /// <summary>
    /// Как запускать супервизор (АДР-002, R0.5b): <c>standalone</c> — отдельный процесс, сессии переживают закрытие окна
    /// (по умолчанию); <c>child</c> — потомок оболочки по stdio, сессии закрываются вместе с окном. В файле — строкой
    /// (<c>"supervisorMode": "standalone"</c>). Не получилось подключиться к отдельному процессу — оболочка откатывается
    /// на потомка и пишет об этом в лог.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter<SupervisorMode>))]
    public SupervisorMode SupervisorMode { get; set; } = SupervisorMode.Standalone;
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
