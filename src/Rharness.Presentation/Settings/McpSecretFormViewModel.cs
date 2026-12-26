using System.Collections.ObjectModel;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>Одно значение, которое сервер ждёт от человека (env пакета или заголовок удалённого): имя, пояснение, обязательно ли.</summary>
public sealed class McpSecretField(string name, string? description, bool isRequired) : ViewModelBase
{
    private string _value = string.Empty;

    public string Name { get; } = name;

    public string? Description { get; } = description;

    public bool IsRequired { get; } = isRequired;

    public string Value
    {
        get => _value;
        set => Set(ref _value, value);
    }

    public string Title => IsRequired ? Name + " *" : Name;

    /// <summary>Пояснение из реестра или наша подсказка про обязательность.</summary>
    public string Hint => Description is { Length: > 0 } text ? text : IsRequired ? "обязательно — без него сервер не запустится" : "необязательно";
}

/// <summary>
/// Что спросить перед установкой сервера из реестра (features 4.32, 4.34): значения <c>env</c> пакета и <c>headers</c>
/// удалённого — все они секреты (хранит супервизор, в ответах маски). Форма нужна, только когда пакет ждёт секрет
/// (<c>isSecret</c>) или удалённый сервер — обязательный заголовок (<c>isRequired</c>); иначе ставим сразу. ? решение дочки.
/// </summary>
public sealed record McpSecretPrompt(IReadOnlyList<McpSecretField> Fields)
{
    public static McpSecretPrompt? From(McpRegistryEntry entry)
    {
        var fields = new List<McpSecretField>();
        if (entry.Packages is { Count: > 0 } package)
        {
            var variables = package[0].EnvironmentVariables ?? [];
            if (!variables.Any(variable => variable.IsSecret == true))
            {
                return null;
            }

            fields.AddRange(variables.Select(variable => new McpSecretField(variable.Name, variable.Description, isRequired: false)));
        }
        else if (entry.Remotes is { Count: > 0 } remote)
        {
            var headers = remote[0].Headers ?? [];
            if (!headers.Any(header => header.IsRequired == true))
            {
                return null;
            }

            fields.AddRange(headers.Select(header => new McpSecretField(header.Name, header.Description, header.IsRequired == true)));
        }
        else
        {
            return null;
        }

        return fields.Count > 0 ? new McpSecretPrompt(fields) : null;
    }
}

/// <summary>Форма значений перед <c>mcp/add</c>: обязательные должны быть заполнены, необязательные можно оставить пустыми; ошибка канала — текстом.</summary>
public sealed class McpSecretFormViewModel : ViewModelBase
{
    private readonly Func<McpSecretFormViewModel, Task> _confirm;
    private readonly Action _cancel;
    private string? _error;

    public McpSecretFormViewModel(McpRegistryItemViewModel item, McpSecretPrompt prompt, Func<McpSecretFormViewModel, Task> confirm, Action cancel, IUiDispatcher dispatcher)
    {
        _confirm = confirm;
        _cancel = cancel;
        Item = item;
        foreach (var secret in prompt.Fields)
        {
            Fields.Add(secret);
            secret.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(McpSecretField.Value))
                {
                    OnPropertyChanged(nameof(CanConfirm));
                    ConfirmCommand?.RaiseCanExecuteChanged();
                }
            };
        }

        ConfirmCommand = new RharnessCommand(() => confirm(this), () => CanConfirm, dispatcher);
        CancelCommand = new RharnessCommand(() =>
        {
            cancel();
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
    }

    public McpRegistryItemViewModel Item { get; }

    public string Title => "Установить «" + Item.Name + "»";

    public string Intro => "Серверу нужны значения. Они хранятся у супервизора (зашифрованы), в сессию попадают через --mcp-config; в канале — только при сохранении.";

    public ObservableCollection<McpSecretField> Fields { get; } = [];

    public string? Error
    {
        get => _error;
        internal set => Set(ref _error, value);
    }

    public bool CanConfirm => Fields.All(item => !item.IsRequired || item.Value.Trim().Length > 0);

    public RharnessCommand ConfirmCommand { get; }

    public RharnessCommand CancelCommand { get; }

    /// <summary>Значения для <c>mcp/add</c>: env — у пакета, headers — у удалённого; пустые не уходим.</summary>
    public (Dictionary<string, string>? Env, Dictionary<string, string>? Headers) Values()
    {
        var filled = Fields.Where(item => item.Value.Trim().Length > 0).ToDictionary(item => item.Name, item => item.Value.Trim());
        return Item.Entry.Packages is { Count: > 0 } ? (filled, null) : (null, filled);
    }

    internal void Fail(Exception error) => Error = ErrorText.Describe(error);

    internal void ClearError() => Error = null;
}
