using Rharness.Presentation.Session;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Форма сервера MCP (features 4.32): «Добавить вручную» или «Изменить». Транспорт — stdio (команда, аргументы через пробел,
/// env) или http/sse (адрес, headers). Значения env/headers — секреты: уходят только в <c>mcp/add|update</c>, в ответах маски
/// (правка — McpEditorViewModel.Variables.cs). Ошибка канала — текстом, форма остаётся открытой.
/// </summary>
public sealed partial class McpEditorViewModel : ViewModelBase
{
    private string _name;
    private McpTransport _transport;
    private string _command;
    private string _args;
    private string _url;
    private string? _error;

    public McpEditorViewModel(McpServerItemViewModel? existing, Func<McpEditorViewModel, Task> save, Action cancel, IUiDispatcher dispatcher)
    {
        ExistingId = existing?.Id;
        IsNew = existing is null;
        _name = existing?.Name ?? string.Empty;
        _transport = existing?.Transport ?? McpTransport.Stdio;
        _command = existing?.Command ?? "npx";
        _args = existing is null ? "-y" : string.Join(' ', existing.Args ?? []);
        _url = existing?.Url ?? string.Empty;
        SaveCommand = new RharnessCommand(() => save(this), () => CanSave, dispatcher);
        CancelCommand = new RharnessCommand(() =>
        {
            cancel();
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        SeedVariables(existing);
        CreateVariableCommands(dispatcher);
    }

    public static IReadOnlyList<ChipOption<McpTransport>> Transports { get; } =
    [
        new(McpTransport.Stdio, "stdio — локальный процесс"),
        new(McpTransport.Http, "http — streamable-http"),
        new(McpTransport.Sse, "sse — сервер-события"),
    ];

    public bool IsNew { get; }

    public string? ExistingId { get; }

    public string Title => IsNew ? "Сервер вручную" : "Сервер «" + Name + "»";

    public string Name
    {
        get => _name;
        set
        {
            if (Set(ref _name, value))
            {
                RaiseChanged(nameof(CanSave), nameof(SaveText));
                SaveCommand?.RaiseCanExecuteChanged();
                if (!IsNew)
                {
                    OnPropertyChanged(nameof(Title));
                }
            }
        }
    }

    public McpTransport Transport
    {
        get => _transport;
        set
        {
            if (Set(ref _transport, value))
            {
                RaiseChanged(nameof(IsStdio), nameof(IsRemote), nameof(LaunchLabel), nameof(CanSave), nameof(SaveText));
            }
        }
    }

    public ChipOption<McpTransport> SelectedTransport
    {
        get => Transports.First(option => option.Value == Transport);
        set
        {
            if (value is not null) // сброс выделения из UI (null) транспорт не трогает
            {
                Transport = value.Value;
            }
        }
    }

    public bool IsStdio => Transport == McpTransport.Stdio;

    public bool IsRemote => !IsStdio;

    /// <summary>Подпись поля запуска: «КОМАНДА» · «АДРЕС».</summary>
    public string LaunchLabel => IsStdio ? "КОМАНДА" : "АДРЕС";

    public string Command
    {
        get => _command;
        set
        {
            if (Set(ref _command, value))
            {
                RaiseChanged(nameof(CanSave), nameof(SaveText));
                SaveCommand?.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>Аргументы через пробел — одна строка; в спеке — массив.</summary>
    public string Args
    {
        get => _args;
        set
        {
            if (Set(ref _args, value))
            {
                RaiseChanged(nameof(CanSave), nameof(SaveText));
                SaveCommand?.RaiseCanExecuteChanged();
            }
        }
    }

    public string Url
    {
        get => _url;
        set
        {
            if (Set(ref _url, value))
            {
                RaiseChanged(nameof(CanSave), nameof(SaveText));
                SaveCommand?.RaiseCanExecuteChanged();
            }
        }
    }

    public string? Error
    {
        get => _error;
        internal set => Set(ref _error, value);
    }

    /// <summary>Имя; для stdio — команда, для удалённого — адрес http(s). Спека не менялась — только имя (секреты целы); менялась — все фиксированные значения заново.</summary>
    public bool CanSave => _name.Trim().Length > 0
        && (IsStdio ? _command.Trim().Length > 0 : Uri.TryCreate(_url.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        && (!IsSpecChanged || FixedValuesReady);

    /// <summary>«Сохранить» при правке спеки предупреждает, что секреты заменятся.</summary>
    public string SaveText => IsSpecChanged ? "Сохранить (заменить значения)" : "Сохранить";

    public RharnessCommand SaveCommand { get; }

    public RharnessCommand CancelCommand { get; }

    internal void Fail(Exception error) => Error = ErrorText.Describe(error);

    internal void ClearError() => Error = null;
}
