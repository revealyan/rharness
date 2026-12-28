using Rharness.Client;

namespace Rharness.Presentation.Remote;

/// <summary>Вариант TTL в селекте диалога: минуты (0 — пока не выключат) и подпись.</summary>
public sealed record TtlOption(int Minutes, string Title);

/// <summary>
/// Remote control (features 6.1–6.3, R0.10b; ответ 13): доступ к сессиям этой машины с телефона — по прямой ссылке
/// <c>http://ip:port/#токен</c> (QR) по LAN / Tailscale; relay — позже. View-model диалога: форма (кому открывать, запуск
/// сессий, TTL) → <c>remote/enable</c> → QR-адрес, статус (<c>remote/status</c> каждые 5 с, пока диалог открыт), клиенты
/// списком с «Отозвать» (<c>remote/revoke</c>), «Выключить» (<c>remote/disable</c>). Без capability <c>remote.control</c>
/// кнопка скрыта (<see cref="IsSupported"/>). Токен — только в <see cref="Url"/> (фрагмент) — его же кодирует QR.
/// Файлы: состояние и команды (это) · .State адрес и срок · .Settings форма · .Enable включение · .Status статус · .Actions отзыв, выключение, опрос.
/// В потоке UI.
/// </summary>
public sealed partial class RemoteControlViewModel : ViewModelBase
{
    private readonly IRemoteApi _api;
    private readonly IUiDispatcher _dispatcher;
    private bool _isOpen;
    private bool _isSupported;
    private bool _isEnabled;
    private bool _isBusy;
    private string? _error;

    public RemoteControlViewModel(IRemoteApi api, IUiDispatcher dispatcher)
    {
        _api = api;
        _dispatcher = dispatcher;
        _selectedTtl = TtlOptions[1]; // 4 часа — как у супервизора по умолчанию
        OpenCommand = new RharnessCommand(() =>
        {
            Open();
            return RefreshAsync();
        }, () => IsSupported && !IsBusy, dispatcher);
        CloseCommand = new RharnessCommand(() =>
        {
            Close();
            return Task.CompletedTask;
        }, dispatcher: dispatcher);
        EnableCommand = new RharnessCommand(EnableAsync, () => IsSupported && !IsEnabled && !IsBusy, dispatcher);
        DisableCommand = new RharnessCommand(DisableAsync, () => IsEnabled && !IsBusy, dispatcher);
        RevokeAllCommand = new RharnessCommand(() => RevokeAsync(null), () => IsEnabled && !IsBusy, dispatcher);
        RefreshCommand = new RharnessCommand(RefreshAsync, () => IsSupported && !IsBusy, dispatcher);
        SelectAddressCommand = new ParameterCommand<Protocol.RemoteAddress>(address => SelectedAddress = address);
    }

    /// <summary>Capability <c>remote.control</c> в handshake — ставит Shell; false — кнопки нет, методы NOT_SUPPORTED.</summary>
    public bool IsSupported
    {
        get => _isSupported;
        set
        {
            if (Set(ref _isSupported, value))
            {
                RaiseCommands();
            }
        }
    }

    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    /// <summary>Remote включён у супервизора (форма скрыта, показан QR и статус).</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        private set
        {
            if (Set(ref _isEnabled, value))
            {
                RaiseChanged(nameof(ShowForm), nameof(ShowStatus), nameof(ScopeText));
                RaiseCommands();
            }
        }
    }

    /// <summary>Запрос к супервизору идёт — кнопки погашены.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                RaiseCommands();
            }
        }
    }

    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    public bool ShowForm => !IsEnabled;

    public bool ShowStatus => IsEnabled;

    public RharnessCommand OpenCommand { get; }

    public RharnessCommand CloseCommand { get; }

    public RharnessCommand EnableCommand { get; }

    public RharnessCommand DisableCommand { get; }

    /// <summary><c>remote/revoke</c> без id: все подключения закрыты, токен новый (QR гаснет у старых телефонов).</summary>
    public RharnessCommand RevokeAllCommand { get; }

    public RharnessCommand RefreshCommand { get; }

    /// <summary>Открыть диалог: статус свежий и опрос каждые 5 с.</summary>
    public void Open()
    {
        IsOpen = true;
        StartPolling();
    }

    public void Close()
    {
        IsOpen = false;
        StopPolling();
    }

    private void RaiseCommands()
    {
        OpenCommand.RaiseCanExecuteChanged();
        EnableCommand.RaiseCanExecuteChanged();
        DisableCommand.RaiseCanExecuteChanged();
        RevokeAllCommand.RaiseCanExecuteChanged();
        RefreshCommand.RaiseCanExecuteChanged();
    }
}
