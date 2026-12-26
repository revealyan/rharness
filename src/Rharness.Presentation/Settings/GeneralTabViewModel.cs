using Rharness.Protocol;
using Rharness.Presentation.Updates;

namespace Rharness.Presentation.Settings;

/// <summary>
/// Вкладка «Общие» (features 5.3–5.7, раздел 5): настройки клиента вне супервизора. R0.5b: «Супервизор — отдельный процесс» —
/// чип <see cref="StandaloneSupervisor"/> (АДР-002): включено — сессии переживают закрытие окна, выключено — потомок оболочки.
/// Пишется сразу в <see cref="IClientSettingsStore"/>; действует со следующего подключения (фабрика читает настройку при
/// старте). Ничего не загружает. ? решение дочки: вид вкладки (DataTemplate) — в SettingsView.axaml, дочерние виды не трогаем.
/// </summary>
public sealed class GeneralTabViewModel : SettingsTabViewModel
{
    private readonly IClientSettingsStore _settings;

    public GeneralTabViewModel(IClientSettingsStore settings, IUiDispatcher dispatcher) : base("Общие", dispatcher)
    {
        _settings = settings;
    }

    /// <summary>«Супервизор: отдельный процесс» (по умолчанию) — иначе «потомок».</summary>
    public bool StandaloneSupervisor
    {
        get => _settings.Settings.SupervisorMode == SupervisorMode.Standalone;
        set
        {
            if (value == StandaloneSupervisor)
            {
                return;
            }

            _settings.Settings.SupervisorMode = value ? SupervisorMode.Standalone : SupervisorMode.Child;
            _settings.Save();
            RaiseChanged(nameof(StandaloneSupervisor), nameof(ModeText));
        }
    }

    /// <summary>Что означает текущий выбор — строкой под чипом.</summary>
    public string ModeText => StandaloneSupervisor
        ? "отдельный процесс: сессии переживают закрытие окна, без окна живёт до таймаута простоя"
        : "потомок оболочки: сессии закрываются вместе с окном";

    public override Task RefreshAsync() => Task.CompletedTask;
}
