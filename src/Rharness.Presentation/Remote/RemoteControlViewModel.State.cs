using Rharness.Protocol;

namespace Rharness.Presentation.Remote;

/// <summary>Состояние включённого доступа: адрес для QR (и выбор среди адресов машины), срок, что разрешено, где слушает.</summary>
public sealed partial class RemoteControlViewModel
{
    private bool _isCopied;
    private string _url = string.Empty;
    private DateTime? _expiresAt;
    private bool _allowStartActive;
    private int _port;
    private string _bindAddress = string.Empty;
    private RemoteAddress[] _addresses = [];
    private RemoteAddress? _selectedAddress;

    /// <summary>Адрес для QR и «Копировать»: выбранный адрес машины с токеном во фрагменте.</summary>
    public string Url
    {
        get => _url;
        private set => Set(ref _url, value);
    }

    /// <summary>Адреса машины. Записи сравниваются по значению: опрос статуса каждые 5 с присылает тот же список — без реального
    /// изменения массив не подменяется, иначе ItemsControl пересоздаёт контейнеры и клик по кнопке адреса попадает в отсоединённый
    /// контейнер (находка headless-теста R0.10b).</summary>
    public RemoteAddress[] Addresses
    {
        get => _addresses;
        private set
        {
            if (_addresses.SequenceEqual(value))
            {
                return;
            }

            _addresses = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAddresses));
            OnPropertyChanged(nameof(ScopeText));
        }
    }

    /// <summary>Несколько адресов — показываем переключатель (LAN / Tailscale).</summary>
    public bool HasAddresses => _addresses.Length > 1;

    /// <summary>Адрес, который в QR сейчас (LAN или Tailscale); смена — новый <see cref="Url"/>.</summary>
    public RemoteAddress? SelectedAddress
    {
        get => _selectedAddress;
        set
        {
            if (Set(ref _selectedAddress, value) && value is { } address)
            {
                Url = address.Url;
            }
        }
    }

    /// <summary>Клик по адресу машины (параметр — адрес): в QR — этот адрес.</summary>
    public ParameterCommand<RemoteAddress> SelectAddressCommand { get; }

    public DateTime? ExpiresAt
    {
        get => _expiresAt;
        private set
        {
            if (Set(ref _expiresAt, value))
            {
                OnPropertyChanged(nameof(RemainingText));
            }
        }
    }

    /// <summary>«Разрешить запуск сессий с телефона» у действующего включения.</summary>
    public bool AllowStartActive
    {
        get => _allowStartActive;
        private set
        {
            if (Set(ref _allowStartActive, value))
            {
                OnPropertyChanged(nameof(AllowStartText));
            }
        }
    }

    /// <summary>Хвост строки статуса: « · запуск сессий разрешён»; пусто — запрещён.</summary>
    public string AllowStartText => AllowStartActive ? " · запуск сессий разрешён" : string.Empty;

    /// <summary>«127.0.0.1:7171» — где слушает.</summary>
    public string EndpointText => $"{_bindAddress}:{_port}";

    /// <summary>«Копировать» нажали — на 2 с «Скопировано».</summary>
    public bool IsCopied
    {
        get => _isCopied;
        private set => Set(ref _isCopied, value);
    }

    /// <summary>«Копировать» в view (буфер обмена — Desktop): на 2 с «Скопировано».</summary>
    public void MarkCopied()
    {
        IsCopied = true;
        _ = Task.Delay(TimeSpan.FromSeconds(2)).ContinueWith(_ => _dispatcher.Post(() => IsCopied = false), TaskScheduler.Default);
    }

    private int Port
    {
        get => _port;
        set
        {
            if (Set(ref _port, value))
            {
                OnPropertyChanged(nameof(EndpointText));
            }
        }
    }

    private string BindAddress
    {
        get => _bindAddress;
        set
        {
            if (Set(ref _bindAddress, value))
            {
                OnPropertyChanged(nameof(EndpointText));
            }
        }
    }
}
