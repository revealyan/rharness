using System.Windows.Input;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Сервер в нашем реестре (features 4.32): имя, транспорт, команда с аргументами или адрес, значения env/headers — масками
/// (секреты канал не пересекают). Вкл/выкл (<c>mcp/toggle</c>), «Изменить» (<c>mcp/update</c>), «Удалить» — команды вкладки.
/// </summary>
public sealed class McpServerItemViewModel : ViewModelBase
{
    private bool _isBusy;
    private bool _isEnabled;

    public McpServerItemViewModel(McpServerInfo info, McpTabViewModel tab)
    {
        Apply(info);
        ToggleCommand = new RharnessCommand(() => tab.ToggleAsync(this), () => !IsBusy, tab.Dispatcher);
        EditCommand = new RharnessCommand(() => tab.EditAsync(this), () => !IsBusy, tab.Dispatcher);
        RemoveCommand = new RharnessCommand(() => tab.RemoveAsync(this), () => !IsBusy, tab.Dispatcher);
    }

    public string Id { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public McpTransport Transport { get; private set; }

    public McpSource Source { get; private set; }

    public string? Command { get; private set; }

    public IReadOnlyList<string>? Args { get; private set; }

    /// <summary>Ключи видны, значения — масками (<c>sk-…6789</c>).</summary>
    public IReadOnlyDictionary<string, string>? Env { get; private set; }

    public string? Url { get; private set; }

    public IReadOnlyDictionary<string, string>? Headers { get; private set; }

    /// <summary>Включённые серверы попадают в <c>--mcp-config</c> новых сессий.</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        internal set
        {
            if (Set(ref _isEnabled, value))
            {
                RaiseChanged(nameof(StateText), nameof(ToggleText));
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        internal set
        {
            if (Set(ref _isBusy, value))
            {
                ToggleCommand.RaiseCanExecuteChanged();
                EditCommand.RaiseCanExecuteChanged();
                RemoveCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string TransportText => Transport switch
    {
        McpTransport.Stdio => "stdio",
        McpTransport.Http => "http",
        _ => "sse",
    };

    public string SourceText => Source == McpSource.Registry ? "из реестра" : "вручную";

    public string StateText => IsEnabled ? "включён" : "выключен";

    /// <summary>Кнопка-переключатель: «Выключить» для включённого, «Включить» для выключенного.</summary>
    public string ToggleText => IsEnabled ? "Выключить" : "Включить";

    /// <summary>«npx -y @upstash/context7-mcp@1.0.25» — одна строка для карточки.</summary>
    public string LaunchText => Transport == McpTransport.Stdio
        ? string.Join(' ', new[] { Command ?? string.Empty }.Concat(Args ?? []))
        : Url ?? string.Empty;

    /// <summary>Строки «КЛЮЧ = маска» для env и headers — по одному на значение.</summary>
    public IReadOnlyList<string> SecretLines =>
        (Transport == McpTransport.Stdio ? Env : Headers)?.Select(pair => $"{pair.Key} = {pair.Value}").ToArray() ?? [];

    public bool HasSecrets => SecretLines.Count > 0;

    public RharnessCommand ToggleCommand { get; }

    public RharnessCommand EditCommand { get; }

    public RharnessCommand RemoveCommand { get; }

    internal void Apply(McpServerInfo info)
    {
        Id = info.Id;
        Name = info.Name;
        Transport = info.Transport;
        Source = info.Source;
        Command = info.Command;
        Args = info.Args;
        Env = info.Env;
        Url = info.Url;
        Headers = info.Headers;
        IsEnabled = info.Enabled;
        RaiseChanged(nameof(Name), nameof(TransportText), nameof(SourceText), nameof(LaunchText), nameof(SecretLines), nameof(HasSecrets));
    }
}
