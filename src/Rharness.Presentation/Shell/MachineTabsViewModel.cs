using System.Collections.ObjectModel;
using Rharness.Protocol;

namespace Rharness.Presentation.Shell;

/// <summary>
/// Одна машина в табах сайдбара (features 2.1 «Машины»): локальный супервизор сейчас, удалённые — R0.10. Имя — из
/// handshake (<c>supervisorName</c>), пока супервизор его не присылает — «Этот компьютер».
/// </summary>
public sealed class MachineTabViewModel(string id, string name) : ViewModelBase
{
    public const string LocalId = "local";

    public string Id { get; } = id;

    public string Name { get; } = name;

    private bool _isActive;

    private bool _isConnected;

    /// <summary>Соединение с этим супервизором установлено.</summary>
    public bool IsConnected
    {
        get => _isConnected;
        internal set => Set(ref _isConnected, value);
    }

    /// <summary>Таб выбран: сессии именно этой машины показаны в списке.</summary>
    public bool IsActive
    {
        get => _isActive;
        internal set => Set(ref _isActive, value);
    }

    /// <summary>Имя локальной машины по handshake: что сказал супервизор, иначе — «Этот компьютер».</summary>
    public static string LocalName(InitializeResult? hello) => string.IsNullOrWhiteSpace(hello?.SupervisorName) ? "Этот компьютер" : hello.SupervisorName!;
}

/// <summary>
/// Табы машин сверху сайдбара. Сейчас одна — локальный супервизор (<see cref="Local"/>); структура готова к удалённым
/// (R0.10): список, активный таб, состояние соединения — но пустых заглушек «VPS» нет.
/// </summary>
public sealed class MachineTabsViewModel : ViewModelBase
{
    public MachineTabsViewModel(InitializeResult? handshake)
    {
        Local = new MachineTabViewModel(MachineTabViewModel.LocalId, MachineTabViewModel.LocalName(handshake)) { IsConnected = true, IsActive = true };
        Machines.Add(Local);
    }

    public ObservableCollection<MachineTabViewModel> Machines { get; } = [];

    /// <summary>Локальный супервизор (режим child, АДР-002).</summary>
    public MachineTabViewModel Local { get; }

    private MachineTabViewModel? _active;

    /// <summary>Выбранный таб; сменить можно только на машину из списка.</summary>
    public MachineTabViewModel? Active
    {
        get => _active ?? Local;
        set
        {
            if (value is null || ReferenceEquals(value, _active))
            {
                return;
            }

            if (Machines.Contains(value))
            {
                var previous = _active;
                _active = value;
                if (previous is not null)
                {
                    previous.IsActive = false;
                }

                value.IsActive = true;
                OnPropertyChanged();
            }
        }
    }
}
