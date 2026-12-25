namespace Rharness.Supervisor.Harnesses;

/// <summary>
/// Шаги установки харнеса — в порядке следования. Если приватный Node уже стоит, первые два шага не отчётываются.
/// Привязка к фазам канала (download · unpack · runtime) — в хосте, ядро о канале не знает.
/// </summary>
public enum InstallStep
{
    /// <summary>Скачивание портабельного Node с nodejs.org (с проверкой контрольной суммы в конце шага).</summary>
    DownloadRuntime,

    /// <summary>Распаковка архива Node в наш каталог.</summary>
    UnpackRuntime,

    /// <summary>npm install пакета харнеса через приватный Node.</summary>
    InstallPackage,

    /// <summary>Готово: маркер записан, указатель current выставлен.</summary>
    Ready,
}

/// <summary>Отчёт о прогрессе: шаг, процент 0–100, текст для человека; для шага загрузки — принятые и ожидаемые байты.</summary>
public sealed record InstallProgress(
    InstallStep Step,
    int Percent,
    string Message,
    long? ReceivedBytes = null,
    long? TotalBytes = null);
