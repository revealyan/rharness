namespace Rharness.Presentation.Updates;

/// <summary>Доступное обновление: версия и заметки о релизе (если источник их дал).</summary>
public sealed record AvailableUpdate(string Version, string? Notes = null);

/// <summary>
/// Обновление приложения (features 5.5) — граница к Velopack: Presentation знает только этот интерфейс,
/// тесты — на фейке; реализация — <c>VelopackUpdater</c> в Desktop.
/// </summary>
public interface IUpdater
{
    /// <summary>Приложение поставлено установщиком (рядом есть Update.exe); иначе — zip или dotnet run, проверять нечего.</summary>
    bool IsInstalled { get; }

    /// <summary>Версия: установленной копии, а без неё — сборки (для вкладки «О программе»).</summary>
    string CurrentVersion { get; }

    /// <summary>Скачанное, но не применённое обновление (перезапустились не сразу) — можно применять без загрузки.</summary>
    AvailableUpdate? PendingUpdate { get; }

    /// <summary>Есть ли новая версия; null — актуально.</summary>
    Task<AvailableUpdate?> CheckAsync(CancellationToken ct = default);

    /// <summary>Качает обновление; прогресс — 0…100.</summary>
    Task DownloadAsync(AvailableUpdate update, IProgress<int> progress, CancellationToken ct = default);

    /// <summary>Применяет скачанное и перезапускает приложение; управления не возвращает — процесс завершает Velopack.</summary>
    void ApplyAndRestart();
}

/// <summary>
/// Метка последней успешной проверки обновлений («не чаще раза в 4 часа», feature 5.5): Desktop хранит её файлом в каталоге
/// данных, тесты — в памяти (<see cref="MemoryUpdateCheckStamp"/>). Неудачная проверка метку не ставит.
/// </summary>
public interface IUpdateCheckStamp
{
    /// <summary>Когда последний раз проверяли успешно (UTC); null — ещё не проверяли.</summary>
    DateTime? LastCheckUtc { get; }

    void Save(DateTime checkedAtUtc);
}

public sealed class MemoryUpdateCheckStamp : IUpdateCheckStamp
{
    public DateTime? LastCheckUtc { get; private set; }

    public void Save(DateTime checkedAtUtc) => LastCheckUtc = checkedAtUtc;
}

/// <summary>
/// Приложение не установлено (zip, dotnet run): версия — из сборки, обновления недоступны.
/// <see cref="CheckAsync"/> бросает — view-model не вызывает его при <c>IsInstalled == false</c>.
/// </summary>
public sealed class UninstalledUpdater : IUpdater
{
    public UninstalledUpdater()
    {
        var version = typeof(UninstalledUpdater).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
        CurrentVersion = $"{version.Major}.{version.Minor}.{version.Build}";
    }

    public bool IsInstalled => false;

    public string CurrentVersion { get; }

    public AvailableUpdate? PendingUpdate => null;

    public Task<AvailableUpdate?> CheckAsync(CancellationToken ct = default) =>
        throw new InvalidOperationException("Приложение не установлено — обновления недоступны.");

    public Task DownloadAsync(AvailableUpdate update, IProgress<int> progress, CancellationToken ct = default) =>
        throw new InvalidOperationException("Приложение не установлено — обновления недоступны.");

    public void ApplyAndRestart() => throw new InvalidOperationException("Приложение не установлено — обновления недоступны.");
}
