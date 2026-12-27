using System.Windows.Input;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Строка публичного реестра MCP (features 4.34): имя, id, описание, как запустится (<c>packages[0]</c>: npm → npx ·
/// pypi → uvx · oci → docker; иначе <c>remotes[0]</c>: http / sse). «Установить» — во вкладку (<c>mcp/add</c> по
/// <c>registryId</c>; секреты спросит форма, если пакет их ждёт). <see cref="IsInstalled"/> — сервер с таким именем уже наш.
/// </summary>
public sealed class McpRegistryItemViewModel : ViewModelBase
{
    private bool _isInstalling;
    private bool _isInstalled;
    private string? _error;

    public McpRegistryItemViewModel(McpRegistryEntry entry, ICommand install)
    {
        Entry = entry;
        InstallCommand = install;
    }

    public McpRegistryEntry Entry { get; }

    public string Id => Entry.Id;

    /// <summary>Имя сервера в нашем реестре — последний сегмент id (<c>io.github.upstash/context7</c> → <c>context7</c>).</summary>
    public string ServerName => Id.Contains('/') ? Id[(Id.LastIndexOf('/') + 1)..] : Id;

    public string Name => Entry.Name;

    public string? Description => Entry.Description;

    public string? Version => Entry.Version;

    public string? RepositoryUrl => Entry.Repository?.Url;

    /// <summary>«npm · npx -y @upstash/context7-mcp@1.0.25» · «pypi · uvx name==1.0» · «oci · docker run» · «http» · «sse» · «нет транспорта».</summary>
    public string LaunchText
    {
        get
        {
            if (Entry.Packages is { Count: > 0 } package)
            {
                var first = package[0];
                var id = first.Version is { Length: > 0 } version
                    ? (first.Registry == McpPackageRegistry.Npm ? $"{first.Name}@{version}" : first.Registry == McpPackageRegistry.Pypi ? $"{first.Name}=={version}" : first.Name)
                    : first.Name;
                return first.Registry switch
                {
                    McpPackageRegistry.Npm => $"npm · npx -y {id}",
                    McpPackageRegistry.Pypi => $"pypi · uvx {id}",
                    McpPackageRegistry.Oci => $"oci · docker run -i --rm {id}",
                    _ => first.Registry.ToString(),
                };
            }

            return Entry.Remotes is { Count: > 0 } remote ? remote[0].Type : "нет транспорта";
        }
    }

    /// <summary>Сколько значений спросит форма (env пакета + заголовки удалённого).</summary>
    public int SecretCount =>
        (Entry.Packages is { Count: > 0 } p ? p[0].EnvironmentVariables?.Count(variable => variable.IsSecret == true) ?? 0 : 0)
        + (Entry.Remotes is { Count: > 0 } r ? r[0].Headers?.Count(header => header.IsRequired == true) ?? 0 : 0);

    public bool IsInstalling
    {
        get => _isInstalling;
        internal set
        {
            if (Set(ref _isInstalling, value))
            {
                RaiseChanged(nameof(InstallText), nameof(IsInstalled));
            }
        }
    }

    /// <summary>Сервер с таким именем уже в «Мои серверы» — повторно не ставим.</summary>
    public bool IsInstalled
    {
        get => _isInstalled;
        internal set
        {
            if (Set(ref _isInstalled, value))
            {
                OnPropertyChanged(nameof(InstallText));
            }
        }
    }

    public string InstallText => IsInstalling ? "ставится…" : IsInstalled ? "установлен" : SecretCount > 0 ? "Установить…" : "Установить";

    public string? Error
    {
        get => _error;
        internal set => Set(ref _error, value);
    }

    public ICommand InstallCommand { get; }
}
