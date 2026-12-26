namespace Rharness.Presentation.Settings;

/// <summary>
/// Строка env/headers в форме сервера. У существующего сервера ключ фиксирован (<see cref="IsFixed"/>), в <see cref="Mask"/> —
/// маска сохранённого значения (канал секрет не отдаёт); <see cref="Value"/> пуст, пока человек не введёт новое.
/// </summary>
public sealed class McpVariableRow : ViewModelBase
{
    private string _key;
    private string _value;

    public McpVariableRow(string key, string value, bool isFixed, string? mask = null)
    {
        _key = key;
        _value = value;
        IsFixed = isFixed;
        Mask = mask;
    }

    public string Key
    {
        get => _key;
        set => Set(ref _key, value);
    }

    public string Value
    {
        get => _value;
        set => Set(ref _value, value);
    }

    /// <summary>Маска сохранённого значения («sk-…6789») — подсказкой в поле.</summary>
    public string? Mask { get; }

    /// <summary>Ключ уже есть на сервере (правка): не редактируется.</summary>
    public bool IsFixed { get; }

    public string Hint => IsFixed
        ? Mask is { } mask ? $"сохранено: {mask} — введите новое значение, чтобы заменить" : "введите значение"
        : string.Empty;
}
