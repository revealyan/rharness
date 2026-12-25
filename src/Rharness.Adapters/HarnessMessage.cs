using System.Text.Json;

namespace Rharness.Adapters;

/// <summary>
/// Одна строка stdout харнеса, разобранная в JSON. <see cref="Json"/> действительна, только пока объект
/// не освобождён: всё, что должно пережить обработку (аргументы инструмента в событии), адаптер клонирует
/// (<see cref="JsonElement.Clone"/>). Строка без JSON — тоже сообщение, но с <see cref="Error"/>.
/// </summary>
public sealed class HarnessMessage : IDisposable
{
    private readonly JsonDocument? _document;

    private HarnessMessage(string line, JsonDocument? document, string? error)
    {
        Line = line;
        _document = document;
        Error = error;
    }

    /// <summary>Сырая строка как пришла (без перевода строки) — для диагностики.</summary>
    public string Line { get; }

    /// <summary>Корневой объект строки; <see cref="JsonValueKind.Undefined"/>, если строка не разобралась.</summary>
    public JsonElement Json => _document?.RootElement ?? default;

    /// <summary>Почему строка не JSON (null, если всё хорошо).</summary>
    public string? Error { get; }

    public bool IsJson => Error is null;

    public static HarnessMessage Parsed(string line, JsonDocument document) => new(line, document, null);

    public static HarnessMessage Malformed(string line, string error) => new(line, null, error);

    public void Dispose() => _document?.Dispose();
}
