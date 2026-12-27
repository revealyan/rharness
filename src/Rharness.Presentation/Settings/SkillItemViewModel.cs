using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Установленный навык (features 4.35): имя, описание, версия; вкл/выкл — <c>skills/toggle</c> (включённый распакован в
/// <c>skills\.claude\skills\&lt;id&gt;</c> и подаётся сессиям, выключенный — только архив), «Удалить» — <c>skills/remove</c>.
/// </summary>
public sealed class SkillItemViewModel : ViewModelBase
{
    private bool _isBusy;
    private bool _isEnabled;
    private string? _description;
    private string? _version;

    public SkillItemViewModel(SkillInfo info, SkillsTabViewModel tab)
    {
        Id = info.Id;
        Name = info.Name;
        Apply(info);
        ToggleCommand = new RharnessCommand(() => tab.ToggleAsync(this), () => !IsBusy, tab.Dispatcher);
        RemoveCommand = new RharnessCommand(() => tab.RemoveAsync(this), () => !IsBusy, tab.Dispatcher);
    }

    public string Id { get; }

    public string Name { get; private set; }

    public string? Description
    {
        get => _description;
        private set => Set(ref _description, value);
    }

    public string? Version
    {
        get => _version;
        private set => Set(ref _version, value);
    }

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
                RemoveCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string StateText => IsEnabled ? "включён" : "выключен";

    /// <summary>Кнопка-переключатель: «Выключить» для включённого, «Включить» для выключенного.</summary>
    public string ToggleText => IsEnabled ? "Выключить" : "Включить";

    public string VersionText => Version is null ? string.Empty : "v" + Version;

    public RharnessCommand ToggleCommand { get; }

    public RharnessCommand RemoveCommand { get; }

    internal void Apply(SkillInfo info)
    {
        Name = info.Name;
        Description = info.Description;
        Version = info.Version;
        IsEnabled = info.Enabled;
    }
}
