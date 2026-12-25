namespace Rharness.Supervisor.Harnesses;

/// <summary>Выпуск портабельного Node для Windows x64 с nodejs.org: версия, контрольная сумма zip, адреса.</summary>
public sealed record NodeRelease(string Version, string Sha256)
{
    /// <summary>
    /// Закреплённый выпуск — LTS v26.15.1. SHA256 архива win-x64 из SHASUMS256.txt на nodejs.org
    /// (https://nodejs.org/dist/v26.15.1/SHASUMS256.txt). Обновление — только нашим релизом.
    /// </summary>
    public static NodeRelease Pinned { get; } = new(
        "v26.15.1",
        "d2547f11d5f9b9d227c73ae32ce7c47ea9acfdf1fe77421268909c5e0c37de1e");

    public string ArchiveFileName => $"node-{Version}-win-x64.zip";

    public string DownloadUrl => $"https://nodejs.org/dist/{Version}/{ArchiveFileName}";

    /// <summary>Корневая папка внутри архива (со слэшем на конце) — отбрасывается при распаковке.</summary>
    public string ArchiveRoot => $"node-{Version}-win-x64/";
}
