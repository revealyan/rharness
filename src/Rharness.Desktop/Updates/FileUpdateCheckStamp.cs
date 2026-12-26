using System.Globalization;
using System.Text;
using Rharness.Presentation.Updates;

namespace Rharness.Desktop.Updates;

/// <summary>
/// Каталог данных оболочки: <c>%LOCALAPPDATA%\rharness-data</c> — тот же корень, что у супервизора
/// (<c>LocalAppDataPathProvider.RootDirectoryName</c>; ссылаться на супервизор оболочка не может — АДР-002).
/// Отдельно от каталога программы <c>%LOCALAPPDATA%\rharness</c>, который ставит и сносит Velopack.
/// <c>RHARNESS_DATA_DIR</c> — переопределение корня (изолированный запуск оболочки живыми проверками, чтобы не трогать
/// данные владельца; супервизор читает ту же переменную).
/// </summary>
internal static class RharnessData
{
    public const string RootDirectoryName = "rharness-data";

    public const string DataDirVariable = "RHARNESS_DATA_DIR";

    public static string Root => Environment.GetEnvironmentVariable(DataDirVariable) is { Length: > 0 } overrideDir
        ? overrideDir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), RootDirectoryName);

    /// <summary>Метка «когда последний раз проверяли обновления» — файлом в каталоге данных.</summary>
    public static string UpdateCheckStampPath => Path.Combine(Root, "update-check.stamp");

    /// <summary>Настройки клиента (<see cref="FileClientSettingsStore"/>): автопроверка обновлений, пропущенная версия и т. п.</summary>
    public static string ClientSettingsPath => Path.Combine(Root, "client-settings.json");

    /// <summary>Раскладка оболочки (<c>FileShellLayoutStore</c>, R0.3): свёрнут ли сайдбар.</summary>
    public static string ShellLayoutPath => Path.Combine(Root, "shell-layout.json");
}

/// <summary>
/// Метка последней проверки обновлений файлом (одна строка, время в UTC, формат ISO 8601 «O»).
/// Best effort: прочитать не вышло — «не проверяли», записать не вышло — молча (проверим снова при старте).
/// </summary>
internal sealed class FileUpdateCheckStamp(string path) : IUpdateCheckStamp
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public DateTime? LastCheckUtc
    {
        get
        {
            try
            {
                var text = File.ReadAllText(path).Trim();
                return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    public void Save(DateTime checkedAtUtc)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, checkedAtUtc.ToString("O", CultureInfo.InvariantCulture), Utf8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // метка — удобство, не обязанность
        }
    }
}
