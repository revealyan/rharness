using System.Text.Json;

namespace Rharness.Presentation.Session;

/// <summary>
/// Один шаг группы инструментов — всё по <c>toolCallId</c>: <c>toolStart</c> создаёт шаг, <c>command</c> / <c>fileEdit</c>
/// уточняют его (раздел 4 протокола: правка и команда — дополнительные факты поверх toolStart/toolEnd), <c>toolEnd</c>
/// закрывает с выводом и таймингом.
/// </summary>
public sealed class ToolStepItem : ViewModelBase
{
    private string? _command;
    private FileChangeViewModel? _fileEdit;
    private string? _output;
    private bool _isError;
    private int? _durationMs;
    private int? _exitCode;
    private bool _truncated;

    public ToolStepItem(string toolCallId, string name, JsonElement input, DateTime at)
    {
        ToolCallId = toolCallId;
        Name = name;
        InputText = input.ValueKind == JsonValueKind.Undefined ? "{}" : input.GetRawText();
        At = at;
    }

    public string ToolCallId { get; }

    public string Name { get; }

    /// <summary>Аргументы сырым JSON — для развёрнутого шага.</summary>
    public string InputText { get; }

    public DateTime At { get; }

    public string? Command
    {
        get => _command;
        private set => Set(ref _command, value);
    }

    public FileChangeViewModel? FileEdit
    {
        get => _fileEdit;
        private set => Set(ref _fileEdit, value);
    }

    public string? Output
    {
        get => _output;
        private set => Set(ref _output, value);
    }

    public bool IsError
    {
        get => _isError;
        private set => Set(ref _isError, value);
    }

    public int? DurationMs
    {
        get => _durationMs;
        private set => Set(ref _durationMs, value);
    }

    public int? ExitCode
    {
        get => _exitCode;
        private set => Set(ref _exitCode, value);
    }

    public bool Truncated
    {
        get => _truncated;
        private set => Set(ref _truncated, value);
    }

    /// <summary>toolEnd пришёл.</summary>
    public bool IsDone => DurationMs is not null;

    /// <summary>Строка шага с именем инструмента: «Bash: dotnet test», «Edit: src/App.cs», «Read C:\work\Program.cs».</summary>
    public string Summary => FileEdit is { } edit ? $"{Name}: {edit.Path}"
        : Command is { } command ? $"{Name}: {command}"
        : $"{Name} {FirstString(InputText)}".TrimEnd();

    /// <summary>Только аргументы — путь правки, команда или первый строковый аргумент: «src/App.cs», «dotnet test». Вид шага в строке рядом даёт view.</summary>
    public string ArgumentsText => FileEdit is { } edit ? edit.Path
        : Command is { } command ? command
        : FirstString(InputText);

    /// <summary>«выполняется» · «готово · 200 мс» · «ошибка · 1 с (код 1)».</summary>
    public string StatusText => !IsDone
        ? "выполняется"
        : IsError
            ? $"ошибка · {Formatting.Duration(DurationMs!.Value)}" + (ExitCode is { } code ? $" (код {code})" : string.Empty)
            : $"готово · {Formatting.Duration(DurationMs!.Value)}";

    /// <summary>Событие command: шаг показывает команду.</summary>
    public void AttachCommand(string command)
    {
        Command = command;
        RaiseChanged(nameof(Summary), nameof(ArgumentsText));
    }

    /// <summary>Событие fileEdit: шаг показывает правку файла с диффом.</summary>
    public void AttachFileEdit(FileChangeViewModel change)
    {
        FileEdit = change;
        RaiseChanged(nameof(Summary), nameof(ArgumentsText));
    }

    /// <summary>Событие toolEnd.</summary>
    public void Complete(string output, bool isError, int durationMs, int? exitCode, bool? truncated)
    {
        Output = output;
        IsError = isError;
        DurationMs = durationMs;
        ExitCode = exitCode;
        Truncated = truncated ?? false;
        OnPropertyChanged(nameof(StatusText));
    }

    /// <summary>Первый строковый аргумент (file_path, command, pattern…) — для свернутой строки шага; нет — пусто.</summary>
    private static string FirstString(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return string.Empty;
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String && property.Value.GetString() is { } text)
                {
                    return text;
                }
            }

            return string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }
}
