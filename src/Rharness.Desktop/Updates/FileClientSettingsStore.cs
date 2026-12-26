using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rharness.Presentation.Updates;

namespace Rharness.Desktop.Updates;

/// <summary>
/// Настройки клиента файлом <c>client-settings.json</c> в каталоге данных (<c>%LOCALAPPDATA%\rharness-data</c>) —
/// обновления: автопроверка, пропущенная версия, «напомнить позже», флаг «обновлено до» (features 5.5).
/// Лучшее усилие: прочитать не вышло (нет файла, битый) — настройки по умолчанию; записать не вышло — молча
/// (обновление продолжит работать в памяти). JSON — только source-gen.
/// </summary>
internal sealed class FileClientSettingsStore : IClientSettingsStore
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public FileClientSettingsStore(string path)
    {
        Path = path;
        Settings = Load(path);
    }

    private static ClientSettings Load(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize(File.ReadAllText(path), ClientSettingsJson.Default.ClientSettings) ?? new ClientSettings()
                : new ClientSettings();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new ClientSettings();
        }
    }

    public string Path { get; }

    public ClientSettings Settings { get; }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path, JsonSerializer.Serialize(Settings, ClientSettingsJson.Default.ClientSettings), Utf8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // настройки — удобство, не обязанность
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ClientSettings))]
internal sealed partial class ClientSettingsJson : JsonSerializerContext
{
}
