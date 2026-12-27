using System.Collections.ObjectModel;
using System.Windows.Input;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Значения сервера в форме (env у stdio, headers у удалённого): строки «ключ = значение». У существующего сервера ключи
/// фиксированы, маски — подсказкой, новое значение вводится заново. <c>mcp/update</c> заменяет секреты целиком
/// (docs/protocol.md, раздел 14), поэтому: если менялось только имя — spec не уходим (секреты целы); если спека менялась —
/// каждое фиксированное значение обязано быть введено заново, иначе «Сохранить» недоступно. ? решение дочки.
/// </summary>
public sealed partial class McpEditorViewModel
{
    private string? _originalSignature;

    public ObservableCollection<McpVariableRow> Variables { get; } = [];

    /// <summary>«Переменные окружения» · «Заголовки».</summary>
    public string VariablesLabel => IsStdio ? "Переменные окружения" : "Заголовки";

    public string ValuesHint => IsNew
        ? "значения — секреты: хранит супервизор, в ответах маски"
        : "при правке введите значения заново — иначе «Сохранить» недоступно (супервизор заменяет секреты целиком)";

    public RharnessCommand AddVariableCommand { get; private set; } = null!;

    public ParameterCommand<McpVariableRow> RemoveVariableCommand { get; private set; } = null!;

    /// <summary>Ключи и маски существующего сервера — в форму (правка); подпись исходной спеки — чтобы понять, менялась ли она.</summary>
    private void SeedVariables(McpServerItemViewModel? existing)
    {
        if (existing is null)
        {
            return;
        }

        var values = existing.Transport == McpTransport.Stdio ? existing.Env : existing.Headers;
        foreach (var pair in values ?? Enumerable.Empty<KeyValuePair<string, string>>())
        {
            AddRow(new McpVariableRow(pair.Key, string.Empty, isFixed: true, mask: pair.Value));
        }

        _originalSignature = Signature();
    }

    private void CreateVariableCommands(IUiDispatcher dispatcher)
    {
        AddVariableCommand = new RharnessCommand(() =>
        {
            if (Variables.Count == 0 || Variables.Any(row => row.Key.Trim().Length > 0))
            {
                AddRow(new McpVariableRow(string.Empty, string.Empty, isFixed: false));
            }

            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        RemoveVariableCommand = new ParameterCommand<McpVariableRow>(row => Variables.Remove(row));
        Variables.CollectionChanged += (_, _) => RaiseChanged(nameof(CanSave), nameof(SaveText));
    }

    private void AddRow(McpVariableRow row)
    {
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(McpVariableRow.Key) or nameof(McpVariableRow.Value))
            {
                RaiseChanged(nameof(CanSave), nameof(SaveText));
                SaveCommand?.RaiseCanExecuteChanged();
            }
        };
        Variables.Add(row);
    }

    /// <summary>Правка: менялась ли спека (транспорт, команда, аргументы, адрес, набор значений). Нет — уйдёт только имя.</summary>
    public bool IsSpecChanged => !IsNew && Signature() != _originalSignature;

    /// <summary>Спека менялась — все фиксированные ключи должны получить новое значение (пустое = секрет удалён, не молча).</summary>
    public bool FixedValuesReady => Variables.Where(row => row.IsFixed).All(row => row.Value.Trim().Length > 0);

    private string Signature() => string.Join("\n", new[] { Transport.ToString(), _command.Trim(), _args.Trim(), _url.Trim() }
        .Concat(Variables.Select(row => row.Key.Trim() + (row.IsFixed ? "=" : "+"))));

    /// <summary>Спецификация для канала: аргументы — массив, значения env/headers — словарь (строки без ключа или без значения не уходят).</summary>
    public McpServerSpec BuildSpec()
    {
        var values = Variables
            .Where(row => row.Key.Trim().Length > 0 && row.Value.Trim().Length > 0)
            .GroupBy(row => row.Key.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last().Value.Trim(), StringComparer.OrdinalIgnoreCase);
        var args = _args.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return IsStdio
            ? new McpServerSpec(McpTransport.Stdio, Command: _command.Trim(), Args: args, Env: values.Count > 0 ? values : null)
            : new McpServerSpec(Transport, Url: _url.Trim(), Headers: values.Count > 0 ? values : null);
    }
}
