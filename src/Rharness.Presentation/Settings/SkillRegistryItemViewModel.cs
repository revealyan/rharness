using System.Windows.Input;
using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>Строка индекса навыков (features 4.35): имя, id (<c>owner/repo/skill</c>), автор, описание; «Установить» — во вкладку (<c>skills/install</c>).</summary>
public sealed class SkillRegistryItemViewModel : ViewModelBase
{
    private bool _isInstalling;
    private bool _isInstalled;
    private string? _error;

    public SkillRegistryItemViewModel(SkillRegistryEntry entry, ICommand install)
    {
        Entry = entry;
        InstallCommand = install;
    }

    public SkillRegistryEntry Entry { get; }

    public string Id => Entry.Id;

    public string Name => Entry.Name;

    public string? Description => Entry.Description;

    /// <summary>«anthropics/skills · pdf» — откуда навык и его имя в репозитории; для skills.sh автор — владелец репозитория.</summary>
    public string SourceText
    {
        get
        {
            var source = Entry.Source ?? (Id.Contains('/') ? Id[..Id.LastIndexOf('/')] : null);
            return source is null || source == Name ? Name : source + " · " + Name;
        }
    }

    public string? Version => Entry.Version;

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

    /// <summary>Навык с таким id уже установлен.</summary>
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

    public string InstallText => IsInstalling ? "ставится…" : IsInstalled ? "установлен" : "Установить";

    public string? Error
    {
        get => _error;
        internal set => Set(ref _error, value);
    }

    public ICommand InstallCommand { get; }
}
