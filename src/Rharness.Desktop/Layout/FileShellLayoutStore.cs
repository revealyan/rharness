using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rharness.Presentation.Shell;

namespace Rharness.Desktop.Layout;

/// <summary>
/// Раскладка оболочки файлом <c>rharness-data\shell-layout.json</c> (R0.3; панели dock — R0.6b) — тот же каталог данных,
/// что у супервизора (<see cref="RharnessData"/>), переживает обновление и удаление программы. Best effort: прочитать
/// не вышло — раскладка по умолчанию, записать не вышло — молча (следующий запуск начнёт с дефолта). JSON — свой
/// маленький контекст (source-gen, отражение выключено на уровне runtime). Файл старой оболочки без <c>panels</c>
/// читается: панели остаются null → dock раскладывает по умолчанию.
/// </summary>
internal sealed class FileShellLayoutStore(string path) : IShellLayoutStore
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public ShellLayout? Load()
    {
        try
        {
            var text = File.ReadAllText(path, Utf8);
            var saved = JsonSerializer.Deserialize(text, LayoutJson.Default.ShellLayout);
            return saved is null ? null : new ShellLayout(saved.SidebarCollapsed, saved.Panels);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public void Save(ShellLayout layout)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(layout, LayoutJson.Default.ShellLayout), Utf8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // раскладка — удобство, не обязанность
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ShellLayout))]
internal sealed partial class LayoutJson : JsonSerializerContext;
