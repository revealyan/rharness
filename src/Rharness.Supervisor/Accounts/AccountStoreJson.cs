using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Rharness.Supervisor.Harnesses;

namespace Rharness.Supervisor.Accounts;

/// <summary>Формат <c>accounts.json</c>: версия + записи. Секретов в файле нет — только метаданные.</summary>
internal sealed record AccountStoreDocument(int Version, List<AccountRecord> Accounts);

/// <summary>Формат <c>defaults.json</c>: версия + база по харнесам.</summary>
internal sealed record DefaultsDocument(int Version, List<HarnessDefaultEntry> Harnesses);

/// <summary>
/// Единственный source-gen контекст супервизора для собственных файлов (отражение выключено на уровне runtime).
/// Файлы — наши, не канал: camelCase как в ProtocolJson, чтобы читались так же; enum — строками.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(AccountStoreDocument))]
[JsonSerializable(typeof(AccountRecord))]
[JsonSerializable(typeof(DefaultsDocument))]
[JsonSerializable(typeof(HarnessDefaultEntry))]
internal sealed partial class AccountStoreJson : JsonSerializerContext
{
    /// <summary>
    /// Экземпляр для файлов: те же настройки, что в атрибуте, плюс читаемая кириллица (имена аккаунтов — «Мой Z.ai»,
    /// а не \uXXXX). Как <see cref="Protocol.ProtocolJson.Wire"/>: атрибут не выражает кодировщик.
    /// </summary>
    public static AccountStoreJson Files { get; } = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });
}

/// <summary>
/// Небольшой JSON-файл состояния в каталоге данных: целиком в памяти, читается лениво, пишется атомарно.
/// Битый файл — <see cref="InvalidDataException"/> с именем файла: молча начать с пустого значило бы потерять данные.
/// </summary>
internal sealed class StateFile<T>(IFileSystem fileSystem, string path, JsonTypeInfo<T> typeInfo, Func<T> empty) where T : class
{
    private readonly object _gate = new();

    public T Load()
    {
        lock (_gate)
        {
            if (!fileSystem.FileExists(path))
            {
                return empty();
            }

            try
            {
                using var stream = fileSystem.OpenRead(path);
                return JsonSerializer.Deserialize(stream, typeInfo) ?? empty();
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"{Path.GetFileName(path)} не читается: {e.Message}", e);
            }
        }
    }

    public void Save(T value)
    {
        lock (_gate)
        {
            AtomicFile.WriteBytes(fileSystem, path, JsonSerializer.SerializeToUtf8Bytes(value, typeInfo));
        }
    }
}
